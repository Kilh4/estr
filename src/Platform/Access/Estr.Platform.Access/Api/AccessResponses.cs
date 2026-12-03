using Estr.Platform.Access.Application;

namespace Estr.Platform.Access.Api;

public sealed record AccessPermissionsResponse(IReadOnlyList<PermissionView> Permissions);

public sealed record AccessRolesResponse(IReadOnlyList<RoleView> Roles);

public sealed record AccessAssignmentsResponse(IReadOnlyList<AssignmentView> Assignments);

public sealed record AccessRevokeRoleResponse(Guid Id, DateTime RevokedAt, string RevokedBy, long AuditSeq);

public sealed record AccessCreateRoleResponse(string Code, string Name, string Description, bool IsSystem, IReadOnlyList<string> Permissions, long AuditSeq);
