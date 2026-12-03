using Estr.Contracts.Abstractions;
using Estr.Persistence;
using Estr.Platform.Organization.Application;
using Estr.Platform.Organization.Domain;
using Npgsql;
using NpgsqlTypes;

namespace Estr.Platform.Organization.Infrastructure;

/// <summary>
/// Organization tables in the tenant schema. Every query also filters on tenant_id: RLS is the second wall, not the only one.
/// The closure table org_unit_paths is written only here, always in the same transaction as the parent_id it reflects.
/// </summary>
public sealed class NpgsqlOrganizationStore : IOrganizationStore
{
    private const string UnitColumns = "u.id, u.code, u.name, u.kind, u.parent_id, u.legal_entity_id, u.function_code, u.status";

    private const string EntityColumns =
        "id, code, name, name_en, vat_number, cr_number, street, building_number, additional_number, district, city, postal_code, status";

    public async Task LockTreeAsync(IUnitOfWork unit, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command("SELECT pg_advisory_xact_lock(hashtextextended(@k, 0))");
        cmd.Parameters.AddWithValue("k", "lock|" + s.Tenant.Id + "|organization.tree");
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<bool> LegalEntityCodeTakenAsync(IUnitOfWork unit, string code, CancellationToken cancellationToken) =>
        await ExistsAsync(unit, "SELECT EXISTS (SELECT 1 FROM legal_entities WHERE tenant_id = @t AND code = @v)", code, cancellationToken);

    public async Task InsertLegalEntityAsync(IUnitOfWork unit, LegalEntity entity, DateTime at, string by, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command(
            $"""
            INSERT INTO legal_entities ({EntityColumns}, tenant_id, created_at, created_by)
            VALUES (@id, @code, @name, @en, @vat, @cr, @street, @building, @additional, @district, @city, @postal, @status, @t, @at, @by)
            """);
        var a = entity.Address;
        cmd.Parameters.AddWithValue("id", entity.Id);
        cmd.Parameters.AddWithValue("code", entity.Code);
        cmd.Parameters.AddWithValue("name", entity.Name);
        cmd.Parameters.Add(Text("en", entity.NameEn));
        cmd.Parameters.Add(Text("vat", entity.VatNumber));
        cmd.Parameters.Add(Text("cr", entity.CrNumber));
        cmd.Parameters.Add(Text("street", a?.Street));
        cmd.Parameters.Add(Text("building", a?.BuildingNumber));
        cmd.Parameters.Add(Text("additional", a?.AdditionalNumber));
        cmd.Parameters.Add(Text("district", a?.District));
        cmd.Parameters.Add(Text("city", a?.City));
        cmd.Parameters.Add(Text("postal", a?.PostalCode));
        cmd.Parameters.AddWithValue("status", entity.Status);
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("at", at);
        cmd.Parameters.AddWithValue("by", by);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<LegalEntity?> FindLegalEntityAsync(IUnitOfWork unit, Guid id, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command($"SELECT {EntityColumns} FROM legal_entities WHERE tenant_id = @t AND id = @id");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("id", id);
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        return await r.ReadAsync(cancellationToken) ? ReadEntity(r) : null;
    }

    public async Task<IReadOnlyList<LegalEntity>> LegalEntitiesAsync(IUnitOfWork unit, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command($"SELECT {EntityColumns} FROM legal_entities WHERE tenant_id = @t ORDER BY code");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        var list = new List<LegalEntity>();
        while (await r.ReadAsync(cancellationToken))
        {
            list.Add(ReadEntity(r));
        }

        return list;
    }

    public async Task<OrgFunction?> FindFunctionAsync(IUnitOfWork unit, string code, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command("SELECT code, name, is_system FROM org_functions WHERE tenant_id = @t AND code = @c");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("c", code);
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        return await r.ReadAsync(cancellationToken) ? new OrgFunction(r.GetString(0), r.GetString(1), r.GetBoolean(2)) : null;
    }

    public async Task<IReadOnlyList<OrgFunction>> FunctionsAsync(IUnitOfWork unit, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command("SELECT code, name, is_system FROM org_functions WHERE tenant_id = @t ORDER BY sort_order, code");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        var list = new List<OrgFunction>();
        while (await r.ReadAsync(cancellationToken))
        {
            list.Add(new OrgFunction(r.GetString(0), r.GetString(1), r.GetBoolean(2)));
        }

        return list;
    }

    public async Task<OrgUnit?> FindUnitAsync(IUnitOfWork unit, Guid id, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command($"SELECT {UnitColumns} FROM org_units u WHERE u.tenant_id = @t AND u.id = @id");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("id", id);
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        return await r.ReadAsync(cancellationToken) ? ReadUnit(r) : null;
    }

    public async Task<bool> UnitCodeTakenAsync(IUnitOfWork unit, string code, CancellationToken cancellationToken) =>
        await ExistsAsync(unit, "SELECT EXISTS (SELECT 1 FROM org_units WHERE tenant_id = @t AND code = @v)", code, cancellationToken);

    public async Task InsertUnitAsync(IUnitOfWork unit, OrgUnit orgUnit, DateTime at, string by, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command(
            """
            INSERT INTO org_units (id, tenant_id, code, name, kind, parent_id, legal_entity_id, function_code, status, created_at, created_by)
            VALUES (@id, @t, @code, @name, @kind, @parent, @le, @fn, @status, @at, @by);
            INSERT INTO org_unit_paths (tenant_id, ancestor_id, descendant_id, depth)
            SELECT @t, p.ancestor_id, @id, p.depth + 1 FROM org_unit_paths p WHERE p.tenant_id = @t AND p.descendant_id = @parent
            UNION ALL
            SELECT @t, @id, @id, 0;
            """);
        cmd.Parameters.AddWithValue("id", orgUnit.Id);
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("code", orgUnit.Code);
        cmd.Parameters.AddWithValue("name", orgUnit.Name);
        cmd.Parameters.AddWithValue("kind", OrgUnitKinds.Code(orgUnit.Kind));
        cmd.Parameters.Add(Uuid("parent", orgUnit.ParentId));
        cmd.Parameters.Add(Uuid("le", orgUnit.LegalEntityId));
        cmd.Parameters.Add(Text("fn", orgUnit.FunctionCode));
        cmd.Parameters.AddWithValue("status", orgUnit.Status);
        cmd.Parameters.AddWithValue("at", at);
        cmd.Parameters.AddWithValue("by", by);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<bool> IsInSubtreeAsync(IUnitOfWork unit, Guid rootId, Guid candidateId, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command("SELECT EXISTS (SELECT 1 FROM org_unit_paths WHERE tenant_id = @t AND ancestor_id = @root AND descendant_id = @c)");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("root", rootId);
        cmd.Parameters.AddWithValue("c", candidateId);
        return await cmd.ExecuteScalarAsync(cancellationToken) is true;
    }

    public async Task MoveUnitAsync(IUnitOfWork unit, Guid moveId, Guid unitId, Guid fromParentId, Guid toParentId, DateTime at, string by, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        // Standard closure-table move: cut every path that enters the subtree from outside, then join the new parent's
        // ancestors to every node of the subtree. Paths inside the subtree are kept as they are.
        await using var cmd = s.Command(
            """
            DELETE FROM org_unit_paths p
            WHERE p.tenant_id = @t
              AND p.descendant_id IN (SELECT descendant_id FROM org_unit_paths WHERE tenant_id = @t AND ancestor_id = @u)
              AND NOT EXISTS (SELECT 1 FROM org_unit_paths sub WHERE sub.tenant_id = @t AND sub.ancestor_id = @u AND sub.descendant_id = p.ancestor_id);
            INSERT INTO org_unit_paths (tenant_id, ancestor_id, descendant_id, depth)
            SELECT @t, a.ancestor_id, d.descendant_id, a.depth + d.depth + 1
            FROM org_unit_paths a
            JOIN org_unit_paths d ON d.tenant_id = @t AND d.ancestor_id = @u
            WHERE a.tenant_id = @t AND a.descendant_id = @to;
            UPDATE org_units SET parent_id = @to WHERE tenant_id = @t AND id = @u;
            INSERT INTO org_unit_moves (id, tenant_id, unit_id, from_parent_id, to_parent_id, moved_at, moved_by)
            VALUES (@move, @t, @u, @from, @to, @at, @by);
            """);
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("u", unitId);
        cmd.Parameters.AddWithValue("from", fromParentId);
        cmd.Parameters.AddWithValue("to", toParentId);
        cmd.Parameters.AddWithValue("move", moveId);
        cmd.Parameters.AddWithValue("at", at);
        cmd.Parameters.AddWithValue("by", by);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<int> ActiveChildrenAsync(IUnitOfWork unit, Guid unitId, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command("SELECT count(*) FROM org_units WHERE tenant_id = @t AND parent_id = @u AND status = 'active'");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("u", unitId);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture);
    }

    public async Task CloseUnitAsync(IUnitOfWork unit, Guid unitId, DateTime at, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command("UPDATE org_units SET status = 'closed', closed_at = @at WHERE tenant_id = @t AND id = @u AND status = 'active'");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("u", unitId);
        cmd.Parameters.AddWithValue("at", at);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task SetLegalEntityAsync(IUnitOfWork unit, Guid unitId, Guid? legalEntityId, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command("UPDATE org_units SET legal_entity_id = @le WHERE tenant_id = @t AND id = @u");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("u", unitId);
        cmd.Parameters.Add(Uuid("le", legalEntityId));
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<OrgUnitRow>> TreeAsync(IUnitOfWork unit, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        // The effective legal entity is the one on the nearest unit, the unit itself included, that has one (BR-ORG03).
        await using var cmd = s.Command(
            $"""
            SELECT {UnitColumns}, eff.id, eff.code, eff.name, f.name
            FROM org_units u
            LEFT JOIN org_functions f ON f.tenant_id = u.tenant_id AND f.code = u.function_code
            LEFT JOIN LATERAL (
                SELECT le.id, le.code, le.name
                FROM org_unit_paths p
                JOIN org_units a ON a.tenant_id = p.tenant_id AND a.id = p.ancestor_id
                JOIN legal_entities le ON le.tenant_id = a.tenant_id AND le.id = a.legal_entity_id
                WHERE p.tenant_id = u.tenant_id AND p.descendant_id = u.id
                ORDER BY p.depth -- estr-allow:order-unique a tree path has exactly one ancestor at each depth
                LIMIT 1
            ) eff ON true
            WHERE u.tenant_id = @t
            ORDER BY u.code
            """);
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        var list = new List<OrgUnitRow>();
        while (await r.ReadAsync(cancellationToken))
        {
            list.Add(new OrgUnitRow(
                ReadUnit(r),
                r.IsDBNull(8) ? null : r.GetGuid(8),
                r.IsDBNull(9) ? null : r.GetString(9),
                r.IsDBNull(10) ? null : r.GetString(10),
                r.IsDBNull(11) ? null : r.GetString(11)));
        }

        return list;
    }

    private static OrgUnit ReadUnit(NpgsqlDataReader r) => new(
        r.GetGuid(0), r.GetString(1), r.GetString(2), OrgUnitKinds.Parse(r.GetString(3)),
        r.IsDBNull(4) ? null : r.GetGuid(4), r.IsDBNull(5) ? null : r.GetGuid(5), r.IsDBNull(6) ? null : r.GetString(6), r.GetString(7));

    private static LegalEntity ReadEntity(NpgsqlDataReader r)
    {
        string? Opt(int i) => r.IsDBNull(i) ? null : r.GetString(i);
        var address = r.IsDBNull(6)
            ? null
            : new NationalAddress(r.GetString(6), r.GetString(7), r.GetString(8), r.GetString(9), r.GetString(10), r.GetString(11));
        return new LegalEntity(r.GetGuid(0), r.GetString(1), r.GetString(2), Opt(3), Opt(4), Opt(5), address, r.GetString(12));
    }

    private static async Task<bool> ExistsAsync(IUnitOfWork unit, string sql, string value, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command(sql);
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("v", value);
        return await cmd.ExecuteScalarAsync(cancellationToken) is true;
    }

    private static NpgsqlParameter Text(string name, string? value) => new(name, NpgsqlDbType.Text) { Value = (object?)value ?? DBNull.Value };

    private static NpgsqlParameter Uuid(string name, Guid? value) => new(name, NpgsqlDbType.Uuid) { Value = value is { } v ? v : DBNull.Value };

    private static INpgsqlTransactionScope Scope(IUnitOfWork unit) => (INpgsqlTransactionScope)unit;
}
