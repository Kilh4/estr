using Estr.Contracts.Abstractions;
using Estr.Kernel;

namespace Estr.Application;

/// <summary>A server process acting for a tenant: the outbox worker, the audit anchor, the integrity run, the migrator.</summary>
public sealed record SystemContext(Estr.Kernel.TenantId Tenant, string Process) : ICommandContext
{
    public string Actor => "system:" + Process;

    public string? OnBehalfOf => null;

    public string CorrelationId { get; } = Process + ":" + Guid.NewGuid().ToString("N");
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
