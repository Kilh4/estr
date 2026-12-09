using Estr.Contracts.Abstractions;
using Estr.Persistence;
using Estr.Platform.Access.Contracts;

namespace Estr.Platform.Access.Infrastructure;

/// <summary>The <see cref="IRoleDirectory"/> contract over the access tables, with the same live and coverage rules as the guard.</summary>
public sealed class RoleDirectory(TimeProvider clock) : IRoleDirectory
{
    private const string Live = "a.revoked_at IS NULL AND a.valid_from <= @now AND (a.valid_to IS NULL OR a.valid_to > @now)";

    public async Task<RoleRef?> RoleAsync(IUnitOfWork unit, string roleCode, CancellationToken cancellationToken)
    {
        var s = (INpgsqlTransactionScope)unit;
        await using var cmd = s.Command(
            """
            SELECT r.code, r.name, coalesce(array_agg(rp.permission ORDER BY rp.permission) FILTER (WHERE rp.permission IS NOT NULL), ARRAY[]::text[])
            FROM roles r LEFT JOIN role_permissions rp ON rp.tenant_id = r.tenant_id AND rp.role_code = r.code
            WHERE r.tenant_id = @t AND r.code = @c
            GROUP BY r.code, r.name
            """);
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("c", roleCode);
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        return await r.ReadAsync(cancellationToken) ? new RoleRef(r.GetString(0), r.GetString(1), r.GetFieldValue<string[]>(2)) : null;
    }

    public async Task<bool> HoldsRoleAsync(IUnitOfWork unit, Guid userId, string roleCode, Guid orgUnitId, CancellationToken cancellationToken) =>
        (await HoldersAsync(unit, roleCode, orgUnitId, userId, cancellationToken)).Count > 0;

    public Task<IReadOnlyList<Guid>> HoldersAsync(IUnitOfWork unit, string roleCode, Guid orgUnitId, CancellationToken cancellationToken) =>
        HoldersAsync(unit, roleCode, orgUnitId, null, cancellationToken);

    public async Task<IReadOnlyList<RoleGrant>> HeldAsync(IUnitOfWork unit, Guid userId, CancellationToken cancellationToken)
    {
        var s = (INpgsqlTransactionScope)unit;
        await using var cmd = s.Command($"SELECT DISTINCT a.role_code, a.unit_id FROM role_assignments a WHERE a.tenant_id = @t AND a.user_id = @user AND {Live} ORDER BY a.role_code, a.unit_id");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("user", userId);
        cmd.Parameters.AddWithValue("now", clock.GetUtcNow().UtcDateTime);
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        var list = new List<RoleGrant>();
        while (await r.ReadAsync(cancellationToken))
        {
            list.Add(new RoleGrant(r.GetString(0), r.GetGuid(1)));
        }

        return list;
    }

    private async Task<IReadOnlyList<Guid>> HoldersAsync(IUnitOfWork unit, string roleCode, Guid orgUnitId, Guid? onlyUser, CancellationToken cancellationToken)
    {
        var s = (INpgsqlTransactionScope)unit;
        await using var cmd = s.Command(
            $"""
            SELECT DISTINCT a.user_id
            FROM role_assignments a
            JOIN org_unit_paths p ON p.tenant_id = a.tenant_id AND p.ancestor_id = a.unit_id AND p.descendant_id = @unit
            WHERE a.tenant_id = @t AND a.role_code = @role AND {Live} AND (@user::uuid IS NULL OR a.user_id = @user::uuid)
            ORDER BY a.user_id
            """);
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("role", roleCode);
        cmd.Parameters.AddWithValue("unit", orgUnitId);
        cmd.Parameters.AddWithValue("now", clock.GetUtcNow().UtcDateTime);
        cmd.Parameters.Add(new Npgsql.NpgsqlParameter("user", NpgsqlTypes.NpgsqlDbType.Uuid) { Value = onlyUser is { } u ? u : DBNull.Value });
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        var list = new List<Guid>();
        while (await r.ReadAsync(cancellationToken))
        {
            list.Add(r.GetGuid(0));
        }

        return list;
    }
}
