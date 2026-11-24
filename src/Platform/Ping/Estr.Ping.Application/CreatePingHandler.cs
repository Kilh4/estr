using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Estr.Application;
using Estr.Ping.Contracts;
using Estr.Ping.Domain;

namespace Estr.Ping.Application;

public interface IPingRepository
{
    void Add(string tenant, PingEntry entry);
}

/// <summary>Thrown when the same idempotency key is reused with a different body (HTTP 409).</summary>
public sealed class IdempotencyConflictException : Exception
{
    public IdempotencyConflictException()
        : base("مفتاح منع التكرار استُعمل لطلب مختلف. استعمل مفتاحًا جديدًا لطلب جديد.")
    {
    }

    public IdempotencyConflictException(string message)
        : base(message)
    {
    }

    public IdempotencyConflictException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// <c>ping.create</c>: validate → idempotency → one transaction { domain rule → save → audit → outbox → outcome }.
/// Same order as the request path in target-architecture §5. The body fingerprint is taken from the typed request
/// (fields the contract does not know are ignored by binding, so they do not change it).
/// Not yet here: permission/place check — the authorisation pipeline is phase 1 (slices 8 and 10).
/// </summary>
public sealed class CreatePingHandler
{
    private readonly IPingRepository _repository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IIdempotencyStore _idempotency;
    private readonly IClock _clock;

    public CreatePingHandler(IPingRepository repository, IUnitOfWork unitOfWork, IIdempotencyStore idempotency, IClock clock)
    {
        _repository = repository;
        _unitOfWork = unitOfWork;
        _idempotency = idempotency;
        _clock = clock;
    }

    public static string Fingerprint(CreatePingRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(request));
        return Convert.ToHexString(SHA256.HashData(bytes));
    }

    public const string Operation = "ping.create";

    public async Task<PingCreated> HandleAsync(CommandContext context, CreatePingRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(request);

        var fingerprint = Fingerprint(request);
        var scope = new IdempotencyScope(context.Tenant, context.Actor, Operation, context.IdempotencyKey);
        var previous = await _idempotency.FindAsync(scope, cancellationToken).ConfigureAwait(false);
        if (previous is not null)
        {
            return Replay(previous, fingerprint);
        }

        var now = _clock.UtcNow;
        var entry = PingEntry.Create(Guid.NewGuid(), request.Message, context.OnBehalfOf, now);
        _repository.Add(context.Tenant, entry);
        _unitOfWork.Audit(new AuditEntry(context.Tenant, context.Actor, context.OnBehalfOf, "ping.create", entry.Id.ToString(), now));
        var evt = new PingCreatedV1(entry.Id, context.Tenant, now);
        _unitOfWork.Enqueue(new OutboxMessage(PingCreatedV1.Type, PingCreatedV1.SchemaVersion, context.IdempotencyKey.Value, JsonSerializer.Serialize(evt)));
        var result = new PingCreated(entry.Id, entry.Message, entry.CreatedAt);
        _unitOfWork.RecordOutcome(scope, new IdempotentOutcome(fingerprint, JsonSerializer.Serialize(result)));
        try
        {
            await _unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (IdempotencyKeyTakenException)
        {
            // A simultaneous retry won the unique constraint. Our transaction left nothing; answer with the winner's result.
            var winner = await _idempotency.FindAsync(scope, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("Idempotency scope reported taken but no outcome is stored.");
            return Replay(winner, fingerprint);
        }

        return result;
    }

    private static PingCreated Replay(IdempotentOutcome stored, string fingerprint)
    {
        if (!string.Equals(stored.BodyFingerprint, fingerprint, StringComparison.Ordinal))
        {
            throw new IdempotencyConflictException();
        }

        return JsonSerializer.Deserialize<PingCreated>(stored.ResultJson)
            ?? throw new InvalidOperationException("Stored idempotent result is empty.");
    }
}
