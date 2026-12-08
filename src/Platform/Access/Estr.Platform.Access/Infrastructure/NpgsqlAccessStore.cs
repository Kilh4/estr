using Estr.Contracts.Abstractions;
using Estr.Persistence;
using Estr.Platform.Access.Application;
using Estr.Platform.Access.Domain;
using Npgsql;
using NpgsqlTypes;

namespace Estr.Platform.Access.Infrastructure;

/// <summary>
/// Access tables in the tenant schema. Coverage goes through org_unit_paths, which Organization keeps for exactly this:
/// an assignment at unit A covers unit B when (A, B) is a path. Every query also filters on tenant_id.
/// </summary>
public sealed class NpgsqlAccessStore : IAccessStore
{
    // A live assignment: not revoked, started, not ended. @now is the server's clock.
    private const string Live = "a.revoked_at IS NULL AND a.valid_from <= @now AND (a.valid_to IS NULL OR a.valid_to > @now)";

    private const string AssignmentColumns =
        "a.id, a.user_id, a.role_code, a.unit_id, a.valid_from, a.valid_to, a.granted_at, a.granted_by, a.revoked_at, a.revoked_by";

    public async Task LockAsync(IUnitOfWork unit, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command("SELECT pg_advisory_xact_lock(hashtextextended(@k, 0))");
        cmd.Parameters.AddWithValue("k", "lock|" + s.Tenant.Id + "|access.grants");
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<IReadOnlySet<string>> HeldOverUnitAsync(IUnitOfWork unit, Guid userId, Guid orgUnitId, DateTime now, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command(
            $"""
            SELECT DISTINCT rp.permission
            FROM role_assignments a
            JOIN role_permissions rp ON rp.tenant_id = a.tenant_id AND rp.role_code = a.role_code
            JOIN org_unit_paths p ON p.tenant_id = a.tenant_id AND p.ancestor_id = a.unit_id AND p.descendant_id = @unit
            WHERE a.tenant_id = @t AND a.user_id = @u AND {Live}
            """);
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("u", userId);
        cmd.Parameters.AddWithValue("unit", orgUnitId);
        cmd.Parameters.AddWithValue("now", now);
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        var set = new HashSet<string>(StringComparer.Ordinal);
        while (await r.ReadAsync(cancellationToken))
        {
            set.Add(r.GetString(0));
        }

        return set;
    }

    public async Task<bool> HoldsOverUnitAsync(IUnitOfWork unit, Guid userId, string permission, Guid orgUnitId, DateTime now, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command(
            $"""
            SELECT EXISTS (
                SELECT 1
                FROM role_assignments a
                JOIN role_permissions rp ON rp.tenant_id = a.tenant_id AND rp.role_code = a.role_code AND rp.permission = @p
                JOIN org_unit_paths p ON p.tenant_id = a.tenant_id AND p.ancestor_id = a.unit_id AND p.descendant_id = @unit
                WHERE a.tenant_id = @t AND a.user_id = @u AND {Live})
            """);
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("u", userId);
        cmd.Parameters.AddWithValue("p", permission);
        cmd.Parameters.AddWithValue("unit", orgUnitId);
        cmd.Parameters.AddWithValue("now", now);
        return await cmd.ExecuteScalarAsync(cancellationToken) is true;
    }

    public async Task<DateTime?> HoldEndsAsync(IUnitOfWork unit, Guid userId, string permission, Guid orgUnitId, DateTime now, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command(
            $"""
            SELECT CASE WHEN bool_or(a.valid_to IS NULL) THEN NULL ELSE max(a.valid_to) END
            FROM role_assignments a
            JOIN role_permissions rp ON rp.tenant_id = a.tenant_id AND rp.role_code = a.role_code AND rp.permission = @p
            JOIN org_unit_paths p ON p.tenant_id = a.tenant_id AND p.ancestor_id = a.unit_id AND p.descendant_id = @unit
            WHERE a.tenant_id = @t AND a.user_id = @u AND {Live}
            """);
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("u", userId);
        cmd.Parameters.AddWithValue("p", permission);
        cmd.Parameters.AddWithValue("unit", orgUnitId);
        cmd.Parameters.AddWithValue("now", now);
        return await cmd.ExecuteScalarAsync(cancellationToken) is DateTime end ? DateTime.SpecifyKind(end, DateTimeKind.Utc) : null;
    }

    public async Task<bool> HoldsAnywhereAsync(IUnitOfWork unit, Guid userId, string permission, DateTime now, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command(
            $"""
            SELECT EXISTS (
                SELECT 1
                FROM role_assignments a
                JOIN role_permissions rp ON rp.tenant_id = a.tenant_id AND rp.role_code = a.role_code AND rp.permission = @p
                WHERE a.tenant_id = @t AND a.user_id = @u AND {Live})
            """);
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("u", userId);
        cmd.Parameters.AddWithValue("p", permission);
        cmd.Parameters.AddWithValue("now", now);
        return await cmd.ExecuteScalarAsync(cancellationToken) is true;
    }

    public async Task<UnitRef?> UnitAsync(IUnitOfWork unit, Guid orgUnitId, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command("SELECT id, code, name, status, parent_id IS NULL FROM org_units WHERE tenant_id = @t AND id = @id");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("id", orgUnitId);
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        return await r.ReadAsync(cancellationToken) ? new UnitRef(r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetString(3) == "active", r.GetBoolean(4)) : null;
    }

    public async Task<UnitRef> HeadOfficeAsync(IUnitOfWork unit, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command("SELECT id, code, name, status FROM org_units WHERE tenant_id = @t AND parent_id IS NULL");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        return await r.ReadAsync(cancellationToken)
            ? new UnitRef(r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetString(3) == "active", true)
            : throw new InvalidOperationException("The tenant has no head office; migration 0003 creates it.");
    }

    public async Task<IReadOnlyList<PermissionEntry>> PermissionsAsync(IUnitOfWork unit, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command("SELECT code, module, name, scope FROM permissions WHERE tenant_id = @t ORDER BY module, code");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        var list = new List<PermissionEntry>();
        while (await r.ReadAsync(cancellationToken))
        {
            list.Add(new PermissionEntry(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3) == "company" ? PermissionScope.Company : PermissionScope.Unit));
        }

        return list;
    }

    public async Task<IReadOnlyList<Role>> RolesAsync(IUnitOfWork unit, CancellationToken cancellationToken) =>
        await ReadRolesAsync(unit, null, cancellationToken);

    public async Task<Role?> RoleAsync(IUnitOfWork unit, string code, CancellationToken cancellationToken) =>
        (await ReadRolesAsync(unit, code, cancellationToken)).SingleOrDefault();

    public async Task InsertRoleAsync(IUnitOfWork unit, Role role, DateTime at, string by, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command(
            """
            INSERT INTO roles (tenant_id, code, name, description, is_system, created_at, created_by) VALUES (@t, @c, @n, @d, false, @at, @by);
            INSERT INTO role_permissions (tenant_id, role_code, permission) SELECT @t, @c, unnest(@p);
            """);
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("c", role.Code);
        cmd.Parameters.AddWithValue("n", role.Name);
        cmd.Parameters.AddWithValue("d", role.Description);
        cmd.Parameters.AddWithValue("at", at);
        cmd.Parameters.AddWithValue("by", by);
        cmd.Parameters.Add(new NpgsqlParameter("p", NpgsqlDbType.Array | NpgsqlDbType.Text) { Value = role.Permissions.ToArray() });
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<bool> LiveAssignmentExistsAsync(IUnitOfWork unit, Guid userId, string roleCode, Guid orgUnitId, DateTime now, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command(
            "SELECT EXISTS (SELECT 1 FROM role_assignments a WHERE a.tenant_id = @t AND a.user_id = @u AND a.role_code = @r AND a.unit_id = @unit AND a.revoked_at IS NULL AND (a.valid_to IS NULL OR a.valid_to > @now))");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("u", userId);
        cmd.Parameters.AddWithValue("r", roleCode);
        cmd.Parameters.AddWithValue("unit", orgUnitId);
        cmd.Parameters.AddWithValue("now", now);
        return await cmd.ExecuteScalarAsync(cancellationToken) is true;
    }

    public async Task InsertAssignmentAsync(IUnitOfWork unit, Assignment assignment, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command(
            """
            INSERT INTO role_assignments (id, tenant_id, user_id, role_code, unit_id, valid_from, valid_to, granted_at, granted_by)
            VALUES (@id, @t, @u, @r, @unit, @from, @to, @at, @by);
            """);
        cmd.Parameters.AddWithValue("id", assignment.Id);
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("u", assignment.UserId);
        cmd.Parameters.AddWithValue("r", assignment.RoleCode);
        cmd.Parameters.AddWithValue("unit", assignment.UnitId);
        cmd.Parameters.AddWithValue("from", assignment.ValidFrom);
        cmd.Parameters.Add(new NpgsqlParameter("to", NpgsqlDbType.TimestampTz) { Value = assignment.ValidTo is { } v ? v : DBNull.Value });
        cmd.Parameters.AddWithValue("at", assignment.GrantedAt);
        cmd.Parameters.AddWithValue("by", assignment.GrantedBy);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<Assignment?> AssignmentAsync(IUnitOfWork unit, Guid id, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command($"SELECT {AssignmentColumns} FROM role_assignments a WHERE a.tenant_id = @t AND a.id = @id");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("id", id);
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        return await r.ReadAsync(cancellationToken) ? ReadAssignment(r) : null;
    }

    public async Task RevokeAsync(IUnitOfWork unit, Guid id, DateTime at, string by, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command("UPDATE role_assignments SET revoked_at = @at, revoked_by = @by WHERE tenant_id = @t AND id = @id AND revoked_at IS NULL");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("id", id);
        cmd.Parameters.AddWithValue("at", at);
        cmd.Parameters.AddWithValue("by", by);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<int> LiveAdministratorsAsync(IUnitOfWork unit, DateTime now, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command(
            $"""
            SELECT count(*) FROM role_assignments a JOIN org_units hq ON hq.tenant_id = a.tenant_id AND hq.id = a.unit_id AND hq.parent_id IS NULL
            WHERE a.tenant_id = @t AND a.role_code = 'system_administrator' AND a.valid_to IS NULL AND {Live}
            """);
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("now", now);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture);
    }

    public Task<IReadOnlyList<AssignmentRow>> AssignmentsUnderAsync(IUnitOfWork unit, Guid orgUnitId, bool history, DateTime now, CancellationToken cancellationToken) =>
        ReadRowsAsync(
            unit,
            $"JOIN org_unit_paths p ON p.tenant_id = a.tenant_id AND p.descendant_id = a.unit_id AND p.ancestor_id = @key WHERE a.tenant_id = @t{(history ? string.Empty : " AND " + Live)}",
            orgUnitId,
            now,
            cancellationToken);

    public Task<IReadOnlyList<AssignmentRow>> AssignmentsOfAsync(IUnitOfWork unit, Guid userId, DateTime now, CancellationToken cancellationToken) =>
        ReadRowsAsync(unit, "WHERE a.tenant_id = @t AND a.user_id = @key", userId, now, cancellationToken);

    private static async Task<IReadOnlyList<AssignmentRow>> ReadRowsAsync(IUnitOfWork unit, string where, Guid key, DateTime now, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command(
            $"""
            SELECT {AssignmentColumns}, r.name, o.code, o.name
            FROM role_assignments a
            JOIN roles r ON r.tenant_id = a.tenant_id AND r.code = a.role_code
            JOIN org_units o ON o.tenant_id = a.tenant_id AND o.id = a.unit_id
            {where}
            ORDER BY o.code, a.user_id, a.role_code, a.granted_at
            """);
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("key", key);
        cmd.Parameters.AddWithValue("now", now);
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        var list = new List<AssignmentRow>();
        while (await r.ReadAsync(cancellationToken))
        {
            // Who the user is comes from Identity's directory, not its table (constitution 10; review finding 6).
            list.Add(new AssignmentRow(ReadAssignment(r), string.Empty, string.Empty, r.GetString(10), r.GetString(11), r.GetString(12)));
        }

        return list;
    }

    private static async Task<IReadOnlyList<Role>> ReadRolesAsync(IUnitOfWork unit, string? code, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command(
            $"""
            SELECT r.code, r.name, r.description, r.is_system, coalesce(array_agg(rp.permission ORDER BY rp.permission) FILTER (WHERE rp.permission IS NOT NULL), ARRAY[]::text[])
            FROM roles r LEFT JOIN role_permissions rp ON rp.tenant_id = r.tenant_id AND rp.role_code = r.code
            WHERE r.tenant_id = @t {(code is null ? string.Empty : "AND r.code = @c")}
            GROUP BY r.code, r.name, r.description, r.is_system
            ORDER BY r.is_system DESC, r.code
            """);
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        if (code is not null)
        {
            cmd.Parameters.AddWithValue("c", code);
        }

        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        var list = new List<Role>();
        while (await r.ReadAsync(cancellationToken))
        {
            list.Add(new Role(r.GetString(0), r.GetString(1), r.GetString(2), r.GetBoolean(3), r.GetFieldValue<string[]>(4)));
        }

        return list;
    }

    private static Assignment ReadAssignment(NpgsqlDataReader r) => new(
        r.GetGuid(0), r.GetGuid(1), r.GetString(2), r.GetGuid(3), r.GetDateTime(4), r.IsDBNull(5) ? null : r.GetDateTime(5),
        r.GetDateTime(6), r.GetString(7), r.IsDBNull(8) ? null : r.GetDateTime(8), r.IsDBNull(9) ? null : r.GetString(9));

    private static INpgsqlTransactionScope Scope(IUnitOfWork unit) => (INpgsqlTransactionScope)unit;
}
