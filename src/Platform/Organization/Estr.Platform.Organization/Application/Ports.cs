using Estr.Contracts.Abstractions;
using Estr.Platform.Organization.Domain;

namespace Estr.Platform.Organization.Application;

/// <summary>A unit as the tree shows it, with the legal entity it acts for (its own, or the nearest ancestor's).</summary>
public sealed record OrgUnitRow(OrgUnit Unit, Guid? EffectiveLegalEntityId, string? EffectiveLegalEntityCode, string? EffectiveLegalEntityName, string? FunctionName);

public sealed record OrgFunction(string Code, string Name, bool IsSystem);

/// <summary>Organization tables of the current tenant, inside the caller's unit of work.</summary>
public interface IOrganizationStore
{
    /// <summary>Serialises every structure change in the tenant, so checks (cycles, closed parents, codes) see a settled tree.</summary>
    Task LockTreeAsync(IUnitOfWork unit, CancellationToken cancellationToken);

    Task<bool> LegalEntityCodeTakenAsync(IUnitOfWork unit, string code, CancellationToken cancellationToken);

    Task InsertLegalEntityAsync(IUnitOfWork unit, LegalEntity entity, DateTime at, string by, CancellationToken cancellationToken);

    Task<LegalEntity?> FindLegalEntityAsync(IUnitOfWork unit, Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<LegalEntity>> LegalEntitiesAsync(IUnitOfWork unit, CancellationToken cancellationToken);

    Task<OrgFunction?> FindFunctionAsync(IUnitOfWork unit, string code, CancellationToken cancellationToken);

    Task<IReadOnlyList<OrgFunction>> FunctionsAsync(IUnitOfWork unit, CancellationToken cancellationToken);

    Task<OrgUnit?> FindUnitAsync(IUnitOfWork unit, Guid id, CancellationToken cancellationToken);

    Task<bool> UnitCodeTakenAsync(IUnitOfWork unit, string code, CancellationToken cancellationToken);

    /// <summary>Inserts the unit and its closure rows (its parent's ancestors plus itself).</summary>
    Task InsertUnitAsync(IUnitOfWork unit, OrgUnit orgUnit, DateTime at, string by, CancellationToken cancellationToken);

    /// <summary>True when <paramref name="candidateId"/> is <paramref name="rootId"/> or lies under it.</summary>
    Task<bool> IsInSubtreeAsync(IUnitOfWork unit, Guid rootId, Guid candidateId, CancellationToken cancellationToken);

    /// <summary>Re-parents the unit, rewrites the closure rows of its whole subtree, and logs the move.</summary>
    Task MoveUnitAsync(IUnitOfWork unit, Guid moveId, Guid unitId, Guid fromParentId, Guid toParentId, DateTime at, string by, CancellationToken cancellationToken);

    Task<int> ActiveChildrenAsync(IUnitOfWork unit, Guid unitId, CancellationToken cancellationToken);

    Task CloseUnitAsync(IUnitOfWork unit, Guid unitId, DateTime at, CancellationToken cancellationToken);

    Task SetLegalEntityAsync(IUnitOfWork unit, Guid unitId, Guid? legalEntityId, CancellationToken cancellationToken);

    Task<IReadOnlyList<OrgUnitRow>> TreeAsync(IUnitOfWork unit, CancellationToken cancellationToken);
}
