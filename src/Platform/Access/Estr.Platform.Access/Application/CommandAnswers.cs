namespace Estr.Platform.Access.Application;

// The stored answers of two Access commands (replayed as-is under the same Idempotency-Key). Named so the OpenAPI contract
// can describe them; they live in Application because the commands build them, and Application never depends on Api.
public sealed record AccessRevokeRoleResponse(Guid Id, DateTime RevokedAt, string RevokedBy, long AuditSeq);

public sealed record AccessCreateRoleResponse(string Code, string Name, string Description, bool IsSystem, IReadOnlyList<string> Permissions, long AuditSeq);
