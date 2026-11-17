using Estr.Kernel;

namespace Estr.Application;

/// <summary>Who is acting, for which tenant. Built by the host from the authenticated request.</summary>
public interface ICommandContext
{
    TenantId Tenant { get; }

    /// <summary>The real actor (user id, device id, or service name).</summary>
    string Actor { get; }

    /// <summary>Set when the actor works under someone else's delegation; audit records both.</summary>
    string? OnBehalfOf { get; }

    string CorrelationId { get; }

    /// <summary>The session the request came in on, when there is one; audit lines carry it (who, from which device and address).</summary>
    Guid? SessionId => null;
}

/// <summary>A server process acting for a tenant: the outbox worker, the audit anchor, the integrity run, the migrator.</summary>
public sealed record SystemContext(Estr.Kernel.TenantId Tenant, string Process) : ICommandContext
{
    public string Actor => "system:" + Process;

    public string? OnBehalfOf => null;

    public string CorrelationId { get; } = Process + ":" + Guid.NewGuid().ToString("N");
}

/// <summary>An event other modules or the outside world may receive. Carried by the outbox only.</summary>
public interface IIntegrationEvent
{
    string EventType { get; }

    int SchemaVersion { get; }
}

public sealed record AuditEntry(string Action, string Entity, string EntityId, object Data);

public sealed record StoredResponse(int StatusCode, string Body);

/// <summary>One transaction for one command: domain change, audit line, outbox event and idempotency record commit together or not at all.</summary>
public interface IUnitOfWork : IAsyncDisposable
{
    ICommandContext Context { get; }

    /// <summary>
    /// Serialises requests with the same key, then returns the first answer if this key was already used with the same body.
    /// Throws <see cref="DomainException"/> (idempotency.key_reused) when the key was used with a different body.
    /// </summary>
    Task<StoredResponse?> ClaimIdempotencyKeyAsync(string key, string operation, string fingerprint, CancellationToken cancellationToken);

    Task RememberResponseAsync(string key, string operation, string fingerprint, StoredResponse response, CancellationToken cancellationToken);

    /// <summary>Writes the event to the outbox in this transaction. <paramref name="deduplicationKey"/> is not a business number.</summary>
    Task EnqueueAsync(IIntegrationEvent integrationEvent, string deduplicationKey, CancellationToken cancellationToken);

    /// <summary>Appends a hash-chained audit line in this transaction and returns its sequence number.</summary>
    Task<long> AuditAsync(AuditEntry entry, CancellationToken cancellationToken);

    Task CommitAsync(CancellationToken cancellationToken);
}

public interface IUnitOfWorkFactory
{
    Task<IUnitOfWork> BeginAsync(ICommandContext context, CancellationToken cancellationToken);

    /// <summary>
    /// A read-only REPEATABLE READ transaction: every query sees the same snapshot. For reports and checks that read several
    /// tables and must not see a half-finished write (estr-sync-integrity §5).
    /// </summary>
    Task<IUnitOfWork> BeginSnapshotAsync(ICommandContext context, CancellationToken cancellationToken);
}
