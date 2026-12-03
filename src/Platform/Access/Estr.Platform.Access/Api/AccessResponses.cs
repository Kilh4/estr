using Estr.Platform.Access.Application;

namespace Estr.Platform.Access.Api;

public sealed record AccessPermissionsResponse(IReadOnlyList<PermissionView> Permissions);

public sealed record AccessRolesResponse(IReadOnlyList<RoleView> Roles);

public sealed record AccessAssignmentsResponse(IReadOnlyList<AssignmentView> Assignments);
