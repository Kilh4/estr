using Estr.Contracts.Abstractions;
using Estr.Persistence;
using Estr.Platform.Lists.Application;
using Estr.Platform.Lists.Domain;
using Npgsql;
using NpgsqlTypes;

namespace Estr.Platform.Lists.Infrastructure;

/// <summary>Lists tables in the tenant schema. Every query also filters on tenant_id: RLS is the second wall, not the only one.</summary>
public sealed class NpgsqlListStore : IListStore
{
    private const string ListColumns = "l.code, l.name, l.description, l.level, l.module, l.origin, l.behavior_required, l.max_items";

    private const string ItemColumns = "i.list_code, i.code, i.name, i.description, i.sort_order, i.origin, i.behaves_like, i.valid_from, i.valid_to";

    public Task LockListAsync(IUnitOfWork unit, string listCode, CancellationToken cancellationToken) =>
        LockAsync(unit, "lists.list|" + listCode, cancellationToken);

    public Task LockCatalogAsync(IUnitOfWork unit, CancellationToken cancellationToken) =>
        LockAsync(unit, "lists.catalog", cancellationToken);

    public async Task<IReadOnlyList<ListSummary>> ListsAsync(IUnitOfWork unit, DateOnly day, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command(
            $"""
            SELECT {ListColumns}, count(i.code), -- estr-allow:count-column LEFT JOIN: a list with no item counts 0, not 1

                   count(i.code) FILTER (WHERE i.valid_from <= @d AND (i.valid_to IS NULL OR i.valid_to > @d))
            FROM choice_lists l
            LEFT JOIN choice_items i ON i.tenant_id = l.tenant_id AND i.list_code = l.code
            WHERE l.tenant_id = @t
            GROUP BY l.tenant_id, l.code
            ORDER BY l.origin, l.code
            """);
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("d", day);
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        var list = new List<ListSummary>();
        while (await r.ReadAsync(cancellationToken))
        {
            list.Add(new ListSummary(ReadList(r), (int)r.GetInt64(8), (int)r.GetInt64(9)));
        }

        return list;
    }

    public async Task<ChoiceList?> FindListAsync(IUnitOfWork unit, string listCode, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command($"SELECT {ListColumns} FROM choice_lists l WHERE l.tenant_id = @t AND l.code = @c");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("c", listCode);
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        return await r.ReadAsync(cancellationToken) ? ReadList(r) : null;
    }

    public async Task<int> TenantListsAsync(IUnitOfWork unit, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command("SELECT count(*) FROM choice_lists WHERE tenant_id = @t AND origin = 'tenant'");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture);
    }

    public async Task<IReadOnlyList<ChoiceItem>> ItemsAsync(IUnitOfWork unit, string listCode, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command($"SELECT {ItemColumns} FROM choice_items i WHERE i.tenant_id = @t AND i.list_code = @l ORDER BY i.sort_order, i.code");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("l", listCode);
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        var list = new List<ChoiceItem>();
        while (await r.ReadAsync(cancellationToken))
        {
            list.Add(ReadItem(r));
        }

        return list;
    }

    public async Task<ChoiceItem?> FindItemAsync(IUnitOfWork unit, string listCode, string itemCode, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command($"SELECT {ItemColumns} FROM choice_items i WHERE i.tenant_id = @t AND i.list_code = @l AND i.code = @c");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("l", listCode);
        cmd.Parameters.AddWithValue("c", itemCode);
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        return await r.ReadAsync(cancellationToken) ? ReadItem(r) : null;
    }

    public async Task InsertListAsync(IUnitOfWork unit, ChoiceList list, DateTime at, string by, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command(
            """
            INSERT INTO choice_lists (tenant_id, code, name, description, level, module, origin, behavior_required, max_items, created_at, created_by)
            VALUES (@t, @code, @name, @description, @level, @module, @origin, @behavior, @max, @at, @by)
            """);
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("code", list.Code);
        cmd.Parameters.AddWithValue("name", list.Name);
        cmd.Parameters.AddWithValue("description", list.Description);
        cmd.Parameters.AddWithValue("level", ChoiceRules.LevelCode(list.Level));
        cmd.Parameters.AddWithValue("module", list.Module);
        cmd.Parameters.AddWithValue("origin", list.IsProduct ? "product" : "tenant");
        cmd.Parameters.AddWithValue("behavior", list.BehaviorRequired);
        cmd.Parameters.AddWithValue("max", list.MaxItems);
        cmd.Parameters.AddWithValue("at", at);
        cmd.Parameters.AddWithValue("by", by);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task InsertItemAsync(IUnitOfWork unit, ChoiceItem item, DateTime at, string by, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command(
            """
            INSERT INTO choice_items (tenant_id, list_code, code, name, description, sort_order, origin, behaves_like, valid_from, valid_to, created_at, created_by)
            VALUES (@t, @list, @code, @name, @description, @sort, @origin, @like, @from, @to, @at, @by)
            """);
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("list", item.ListCode);
        cmd.Parameters.AddWithValue("code", item.Code);
        cmd.Parameters.AddWithValue("name", item.Name);
        cmd.Parameters.AddWithValue("description", item.Description);
        cmd.Parameters.AddWithValue("sort", item.SortOrder);
        cmd.Parameters.AddWithValue("origin", item.IsProduct ? "product" : "tenant");
        cmd.Parameters.Add(new NpgsqlParameter("like", NpgsqlDbType.Text) { Value = (object?)item.BehavesLike ?? DBNull.Value });
        cmd.Parameters.AddWithValue("from", item.ValidFrom);
        cmd.Parameters.Add(Day("to", item.ValidTo));
        cmd.Parameters.AddWithValue("at", at);
        cmd.Parameters.AddWithValue("by", by);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task UpdateItemAsync(IUnitOfWork unit, ChoiceItem item, DateTime at, string by, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command(
            """
            UPDATE choice_items SET name = @name, description = @description, sort_order = @sort, valid_to = @to, changed_at = @at, changed_by = @by
            WHERE tenant_id = @t AND list_code = @list AND code = @code
            """);
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("list", item.ListCode);
        cmd.Parameters.AddWithValue("code", item.Code);
        cmd.Parameters.AddWithValue("name", item.Name);
        cmd.Parameters.AddWithValue("description", item.Description);
        cmd.Parameters.AddWithValue("sort", item.SortOrder);
        cmd.Parameters.Add(Day("to", item.ValidTo));
        cmd.Parameters.AddWithValue("at", at);
        cmd.Parameters.AddWithValue("by", by);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task LockAsync(IUnitOfWork unit, string what, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command("SELECT pg_advisory_xact_lock(hashtextextended(@k, 0))");
        cmd.Parameters.AddWithValue("k", "lock|" + s.Tenant.Id + "|" + what);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    private static ChoiceList ReadList(NpgsqlDataReader r) => new(
        r.GetString(0), r.GetString(1), r.GetString(2), ChoiceRules.ParseLevel(r.GetString(3)), r.GetString(4),
        r.GetString(5) == "product", r.GetBoolean(6), r.GetInt32(7));

    private static ChoiceItem ReadItem(NpgsqlDataReader r) => new(
        r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetInt32(4), r.GetString(5) == "product",
        r.IsDBNull(6) ? null : r.GetString(6), r.GetFieldValue<DateOnly>(7), r.IsDBNull(8) ? null : r.GetFieldValue<DateOnly>(8));

    private static NpgsqlParameter Day(string name, DateOnly? value) => new(name, NpgsqlDbType.Date) { Value = value is { } v ? v : DBNull.Value };

    private static INpgsqlTransactionScope Scope(IUnitOfWork unit) => (INpgsqlTransactionScope)unit;
}
