namespace Estr.Application;

/// <summary>Clock as a dependency so tests control time.</summary>
public interface IClock
{
    DateTimeOffset UtcNow { get; }
}

/// <summary>An integration event written in the same transaction as the change (outbox, constitution 14).</summary>
public sealed record OutboxMessage(string Type, int SchemaVersion, string IdempotencyKey, string PayloadJson);

/// <summary>An audit line: real actor, on whose behalf, what happened.</summary>
public sealed record AuditEntry(string Tenant, string Actor, string OnBehalfOf, string Action, string Subject, DateTimeOffset At);

/// <summary>
/// One database transaction. Domain change, audit line and outbox message are committed together or not at all.
/// </summary>
public interface IUnitOfWork
{
    void Audit(AuditEntry entry);

    void Enqueue(OutboxMessage message);

    /// <summary>Stores the command's result under its idempotency scope, in the same transaction.</summary>
    void RecordOutcome(IdempotencyScope scope, IdempotentOutcome outcome);

    /// <summary>
    /// Commits everything or nothing. Throws <see cref="IdempotencyKeyTakenException"/> when another transaction
    /// committed the same scope first (unique constraint on the scope); nothing of this transaction is kept.
    /// </summary>
    Task CommitAsync(CancellationToken cancellationToken);
}

/// <summary>
/// The key is unique per tenant, actor and operation, so another user or another command reusing the same
/// key string never receives this result.
/// </summary>
public sealed record IdempotencyScope(string Tenant, string Actor, string Operation, IdempotencyKey Key);

/// <summary>Stored outcome of a command for its idempotency scope and body fingerprint.</summary>
public sealed record IdempotentOutcome(string BodyFingerprint, string ResultJson);

public interface IIdempotencyStore
{
    Task<IdempotentOutcome?> FindAsync(IdempotencyScope scope, CancellationToken cancellationToken);
}

/// <summary>A concurrent request with the same idempotency scope committed first.</summary>
public sealed class IdempotencyKeyTakenException : Exception
{
    public IdempotencyKeyTakenException()
    {
    }

    public IdempotencyKeyTakenException(string message)
        : base(message)
    {
    }

    public IdempotencyKeyTakenException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
