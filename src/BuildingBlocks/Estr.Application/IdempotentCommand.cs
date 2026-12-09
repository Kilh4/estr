using Estr.Contracts.Abstractions;
using Estr.Kernel;

namespace Estr.Application;

/// <summary>The stored answer of a command, and whether it was replayed for a repeated Idempotency-Key.</summary>
public sealed record CommandResult(StoredResponse Response, bool Replayed);

/// <summary>
/// One write command in one transaction (constitution 6): claim the key, run the body, remember the answer, commit.
/// A repeated key with the same request returns the first answer; with a different request it is refused.
/// A refusal inside the body rolls everything back and stores nothing, so the caller may correct and resend.
/// The actor is part of the fingerprint: another user who sends the same key and body is refused, never handed the first
/// user's answer (review finding 16).
/// </summary>
public static class IdempotentCommand
{
    public static async Task<CommandResult> RunAsync(
        IUnitOfWorkFactory units,
        ICommandContext context,
        string idempotencyKey,
        string operation,
        string fingerprint,
        Func<IUnitOfWork, Task<StoredResponse>> body,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(units);
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(context);
        fingerprint = RequestFingerprint.ForActor(context.Actor, fingerprint);
        await using var unit = await units.BeginAsync(context, cancellationToken);
        var previous = await unit.ClaimIdempotencyKeyAsync(idempotencyKey, operation, fingerprint, cancellationToken);
        if (previous is not null)
        {
            return new CommandResult(previous, Replayed: true);
        }

        var response = await body(unit);
        await unit.RememberResponseAsync(idempotencyKey, operation, fingerprint, response, cancellationToken);
        await unit.CommitAsync(cancellationToken);
        return new CommandResult(response, Replayed: false);
    }
}
