using Estr.Contracts.Abstractions;
using System.Globalization;
using System.Text.Json;
using Estr.Application;
using Estr.Kernel;
using Estr.Platform.Diagnostics.Contracts;
using Estr.Platform.Diagnostics.Domain;

namespace Estr.Platform.Diagnostics.Application;

public sealed record CreatePing(string? Message);

public sealed record PingView(Guid Id, string Message, string CreatedBy, string CreatedAt, long AuditSeq)
{
    public static PingView From(Ping ping, long auditSeq) =>
        new(ping.Id, ping.Message, ping.CreatedBy, ping.CreatedAt.ToString("yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'", CultureInfo.InvariantCulture), auditSeq);
}

public sealed record CommandOutcome(StoredResponse Response, bool Replayed);

public interface IPingStore
{
    Task InsertAsync(IUnitOfWork unitOfWork, Ping ping, CancellationToken cancellationToken);

    Task<(Ping Ping, long AuditSeq)?> FindAsync(IUnitOfWork unitOfWork, Guid id, CancellationToken cancellationToken);
}

/// <summary>ping.create: one transaction holds the row, the audit line, the outbox event and the idempotency answer.</summary>
public sealed class CreatePingHandler(IUnitOfWorkFactory units, IPingStore store, TimeProvider clock)
{
    public const string Operation = "diagnostics.ping.create";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<CommandOutcome> HandleAsync(ICommandContext context, CreatePing command, string idempotencyKey, CancellationToken cancellationToken)
    {
        var fingerprint = RequestFingerprint.ForActor(context.Actor, RequestFingerprint.Of(command));
        await using var unit = await units.BeginAsync(context, cancellationToken);
        var previous = await unit.ClaimIdempotencyKeyAsync(idempotencyKey, Operation, fingerprint, cancellationToken);
        if (previous is not null)
        {
            return new CommandOutcome(previous, Replayed: true);
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var ping = Ping.Create(command.Message, context.Actor, new DateTime(now.Ticks - (now.Ticks % 10), DateTimeKind.Utc));
        await store.InsertAsync(unit, ping, cancellationToken);
        var seq = await unit.AuditAsync(new AuditEntry(Operation, "ping", ping.Id.ToString(), new { ping.Message }), cancellationToken);
        await unit.EnqueueAsync(new PingCreatedV1(ping.Id, ping.Message, ping.CreatedAt), $"{Operation}:{idempotencyKey}", cancellationToken);
        var response = new StoredResponse(201, JsonSerializer.Serialize(PingView.From(ping, seq), Json));
        await unit.RememberResponseAsync(idempotencyKey, Operation, fingerprint, response, cancellationToken);
        await unit.CommitAsync(cancellationToken);
        return new CommandOutcome(response, Replayed: false);
    }
}

public sealed class GetPingHandler(IUnitOfWorkFactory units, IPingStore store)
{
    public async Task<PingView?> HandleAsync(ICommandContext context, Guid id, CancellationToken cancellationToken)
    {
        await using var unit = await units.BeginAsync(context, cancellationToken);
        var found = await store.FindAsync(unit, id, cancellationToken);
        return found is { } f ? PingView.From(f.Ping, f.AuditSeq) : null;
    }
}
