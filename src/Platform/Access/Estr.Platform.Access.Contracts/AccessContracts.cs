using Estr.Contracts.Abstractions;
using Estr.Kernel;

namespace Estr.Platform.Access.Contracts;

/// <summary>Access's own permission codes. Each module owns its codes in its Contracts and adds them to the catalog in a migration.</summary>
public static class Permissions
{
    public const string GrantsView = "access.grants.view";
    public const string GrantsManage = "access.grants.manage";
    public const string RolesManage = "access.roles.manage";
}

/// <summary>A user was given a role over a unit (and everything under it). Schema version 1.</summary>
public sealed record RoleGrantedV1(Guid AssignmentId, Guid UserId, string RoleCode, Guid UnitId, DateTime? ValidTo) : IIntegrationEvent
{
    public string EventType => "access.role.granted";

    public int SchemaVersion => 1;
}

/// <summary>A role assignment was revoked. Schema version 1.</summary>
public sealed record RoleRevokedV1(Guid AssignmentId, Guid UserId, string RoleCode, Guid UnitId) : IIntegrationEvent
{
    public string EventType => "access.role.revoked";

    public int SchemaVersion => 1;
}

/// <summary>A new role was defined from permissions. Schema version 1.</summary>
public sealed record RoleCreatedV1(string RoleCode, IReadOnlyList<string> Permissions) : IIntegrationEvent
{
    public string EventType => "access.role.created";

    public int SchemaVersion => 1;
}

/// <summary>A role as another module reads it: its name and the permissions it carries.</summary>
public sealed record RoleRef(string Code, string Name, IReadOnlyList<string> Permissions);

/// <summary>A live role assignment of a user: the role and the organization unit it is held at (it covers that unit and everything under it).</summary>
public sealed record RoleGrant(string RoleCode, Guid UnitId);

/// <summary>
/// Who holds a role over a unit, for modules that route work to roles (Workflow). An assignment at a unit covers the unit
/// and everything under it, the same rule as permissions. All reads run inside the caller's unit of work.
/// </summary>
public interface IRoleDirectory
{
    Task<RoleRef?> RoleAsync(IUnitOfWork unit, string roleCode, CancellationToken cancellationToken);

    /// <summary>Whether the user holds the role, live now, over the organization unit.</summary>
    Task<bool> HoldsRoleAsync(IUnitOfWork unit, Guid userId, string roleCode, Guid orgUnitId, CancellationToken cancellationToken);

    /// <summary>The users who hold the role, live now, over the organization unit.</summary>
    Task<IReadOnlyList<Guid>> HoldersAsync(IUnitOfWork unit, string roleCode, Guid orgUnitId, CancellationToken cancellationToken);

    /// <summary>
    /// The user's live assignments (role and unit), so a module can filter its own rows by "holds the role over the row's unit"
    /// in its own SQL instead of asking once per row. The same live rule as <see cref="HoldsRoleAsync"/>.
    /// </summary>
    Task<IReadOnlyList<RoleGrant>> HeldAsync(IUnitOfWork unit, Guid userId, CancellationToken cancellationToken);
}
