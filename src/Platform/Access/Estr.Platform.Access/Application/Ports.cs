using Estr.Contracts.Abstractions;
using Estr.Platform.Access.Domain;

namespace Estr.Platform.Access.Application;

/// <summary>An organization unit as access needs it. Read from Organization's published tables (org_units, org_unit_paths).</summary>
public sealed record UnitRef(Guid Id, string Code, string Name, bool IsActive, bool IsHeadOffice);

/// <summary>An assignment with the names a person reads. The store fills role and unit; the user's names come from Identity.</summary>
public sealed record AssignmentRow(Assignment Assignment, string Username, string DisplayName, string RoleName, string UnitCode, string UnitName);

/// <summary>Access tables of the current tenant, inside the caller's unit of work. "Now" is passed in: the server's clock decides.</summary>
public interface IAccessStore
{
    /// <summary>Serialises grants and revokes in the tenant, so "the last administrator" and "already granted" are decided once.</summary>
    Task LockAsync(IUnitOfWork unit, CancellationToken cancellationToken);

    Task<IReadOnlySet<string>> HeldOverUnitAsync(IUnitOfWork unit, Guid userId, Guid orgUnitId, DateTime now, CancellationToken cancellationToken);

    Task<bool> HoldsOverUnitAsync(IUnitOfWork unit, Guid userId, string permission, Guid orgUnitId, DateTime now, CancellationToken cancellationToken);

    /// <summary>
    /// When the user's hold of <paramref name="permission"/> over the unit ends: the latest end among the live assignments that
    /// give it, or null when one of them never ends (or none gives it; callers check holding first).
    /// </summary>
    Task<DateTime?> HoldEndsAsync(IUnitOfWork unit, Guid userId, string permission, Guid orgUnitId, DateTime now, CancellationToken cancellationToken);

    Task<bool> HoldsAnywhereAsync(IUnitOfWork unit, Guid userId, string permission, DateTime now, CancellationToken cancellationToken);

    Task<UnitRef?> UnitAsync(IUnitOfWork unit, Guid orgUnitId, CancellationToken cancellationToken);

    Task<UnitRef> HeadOfficeAsync(IUnitOfWork unit, CancellationToken cancellationToken);

    Task<IReadOnlyList<PermissionEntry>> PermissionsAsync(IUnitOfWork unit, CancellationToken cancellationToken);

    Task<IReadOnlyList<Role>> RolesAsync(IUnitOfWork unit, CancellationToken cancellationToken);

    Task<Role?> RoleAsync(IUnitOfWork unit, string code, CancellationToken cancellationToken);

    Task InsertRoleAsync(IUnitOfWork unit, Role role, DateTime at, string by, CancellationToken cancellationToken);

    Task<bool> LiveAssignmentExistsAsync(IUnitOfWork unit, Guid userId, string roleCode, Guid orgUnitId, DateTime now, CancellationToken cancellationToken);

    Task InsertAssignmentAsync(IUnitOfWork unit, Assignment assignment, CancellationToken cancellationToken);

    Task<Assignment?> AssignmentAsync(IUnitOfWork unit, Guid id, CancellationToken cancellationToken);

    Task RevokeAsync(IUnitOfWork unit, Guid id, DateTime at, string by, CancellationToken cancellationToken);

    /// <summary>Live system administrators at the head office.</summary>
    Task<int> LiveAdministratorsAsync(IUnitOfWork unit, DateTime now, CancellationToken cancellationToken);

    /// <summary>Assignments at the unit and every unit under it; with <paramref name="history"/>, revoked and ended ones too.</summary>
    Task<IReadOnlyList<AssignmentRow>> AssignmentsUnderAsync(IUnitOfWork unit, Guid orgUnitId, bool history, DateTime now, CancellationToken cancellationToken);

    Task<IReadOnlyList<AssignmentRow>> AssignmentsOfAsync(IUnitOfWork unit, Guid userId, DateTime now, CancellationToken cancellationToken);
}
