using Estr.Persistence;
using Estr.Testing;
using Npgsql;

namespace Estr.IntegrationTests;

/// <summary>
/// Migration 0012 (workflow amounts to numeric(19,4) plus a currency per row): on a real PostgreSQL, rows written before it
/// keep their values and become SAR, the new columns have the right types, and a four-decimal amount round-trips.
/// </summary>
public sealed class WorkflowMoneyMigrationTests
{
    private const string Schema = "t_before";

    private static readonly (string Table, string Column)[] AmountColumns =
    [
        ("approval_route_steps", "min_amount"), ("approval_route_steps", "max_amount"),
        ("approval_requests", "amount"), ("approval_requests", "approved_amount"),
        ("approval_request_steps", "min_amount"), ("approval_request_steps", "max_amount"), ("approval_request_steps", "approved_amount"),
        ("general_requests", "amount"),
    ];

    private static readonly string[] CurrencyTables = ["approval_route_steps", "approval_requests", "approval_request_steps", "general_requests"];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Rows_written_before_0012_keep_their_values_become_sar_and_the_columns_hold_four_decimals()
    {
        await using var db = await PostgresFixture.CreateAsync(Ct);
        await InstallTenantThroughAsync(db, "before", 11);
        await SeedBeforeAsync(db);
        Assert.All(await ColumnShapesAsync(db, AmountColumns.Select(c => c.Table).Distinct()), c => Assert.Equal((18, 2), (c.Precision, c.Scale)));
        Assert.DoesNotContain(await CurrencyColumnsAsync(db), _ => true);

        // 0012 alone: every amount column is numeric(19,4).
        await TenantAtVersion.ApplyAsync(db, "before", 12, 12, Ct);
        var shapes = await ColumnShapesAsync(db, AmountColumns.Select(c => c.Table).Distinct());
        foreach (var (table, column) in AmountColumns)
        {
            var shape = shapes.Single(s => s.Table == table && s.Column == column);
            Assert.Equal((19, 4), (shape.Precision, shape.Scale));
        }

        // Then the real migrator, twice, to the latest: 0013 makes the same columns money_amount (refused, never rounded).
        await db.Migrator.ApplyAsync(db.AppRole, TextWriter.Null, Ct);
        await db.Migrator.ApplyAsync(db.AppRole, TextWriter.Null, Ct);
        Assert.Equal(AmountColumns.Select(c => c.Table + "." + c.Column).Order(StringComparer.Ordinal),
            await ScalarListAsync(db, $"SELECT table_name || '.' || column_name FROM information_schema.columns WHERE table_schema = '{Schema}' AND domain_name = 'money_amount' ORDER BY 1"));

        var currencies = await CurrencyColumnsAsync(db);
        Assert.Equal(CurrencyTables.Order(StringComparer.Ordinal), currencies.Select(c => c.Table).Order(StringComparer.Ordinal));
        Assert.All(currencies, c => Assert.Equal(("character", 3, "NO", null), (c.Type, c.Length, c.Nullable, c.Default)));
        foreach (var table in CurrencyTables)
        {
            Assert.Equal(["SAR"], await ScalarListAsync(db, $"SELECT DISTINCT currency FROM {Schema}.{table}"));
            Assert.True(await CountAsync(db, $"SELECT count(*) FROM {Schema}.{table}") > 0, table);
        }

        Assert.Equal(["123.4500"], await ScalarListAsync(db, $"SELECT amount::text FROM {Schema}.approval_requests"));
        Assert.Equal(["123.4500"], await ScalarListAsync(db, $"SELECT approved_amount::text FROM {Schema}.approval_request_steps"));
        Assert.Equal(["0.0000|1500.5000"], await ScalarListAsync(db, $"SELECT min_amount::text || '|' || max_amount::text FROM {Schema}.approval_route_steps"));
        Assert.Equal(["99.9900"], await ScalarListAsync(db, $"SELECT amount::text FROM {Schema}.general_requests"));
        Assert.DoesNotContain(await db.Migrator.VerifyAsync(Ct), f => f.Area is "migration" or "invariant workflow.sql");
    }

    [Fact]
    public async Task Under_0012_a_four_decimal_amount_round_trips_and_the_currency_rules_hold_and_0013_then_names_it()
    {
        await using var db = await PostgresFixture.CreateAsync(Ct);
        await InstallTenantThroughAsync(db, "before", 11);
        await SeedBeforeAsync(db);
        await TenantAtVersion.ApplyAsync(db, "before", 12, 12, Ct);

        await ExecuteAsync(db, $"INSERT INTO {Schema}.general_requests (tenant_id, id, unit_id, subject, amount, currency, created_by, created_at) SELECT tenant_id, gen_random_uuid(), id, 'four', 1234.5678, 'SAR', gen_random_uuid(), now() FROM {Schema}.org_units");
        await using (var read = db.Admin.CreateCommand($"SELECT amount FROM {Schema}.general_requests WHERE subject = 'four'"))
        {
            Assert.Equal(1234.5678m, Assert.IsType<decimal>(await read.ExecuteScalarAsync(Ct)));
        }

        var lower = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(db, $"INSERT INTO {Schema}.general_requests (tenant_id, id, unit_id, subject, amount, currency, created_by, created_at) SELECT tenant_id, gen_random_uuid(), id, 'lower', 1, 'sar', gen_random_uuid(), now() FROM {Schema}.org_units"));
        Assert.Equal("23514", lower.SqlState);
        var missing = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(db, $"INSERT INTO {Schema}.general_requests (tenant_id, id, unit_id, subject, amount, created_by, created_at) SELECT tenant_id, gen_random_uuid(), id, 'none', 1, gen_random_uuid(), now() FROM {Schema}.org_units"));
        Assert.Equal("23502", missing.SqlState);

        // 0013 holds SAR at two decimals, so it does not run over the four-decimal row: its preflight names it and nothing changes.
        var stopped = await Assert.ThrowsAsync<MigrationFailedException>(() => db.Migrator.ApplyAsync(db.AppRole, TextWriter.Null, Ct));
        Assert.Equal(("t_before", "0013_workflow_money_currency_scale.sql"), (stopped.Schema, stopped.Migration));
        Assert.Contains(stopped.Offenders, o => o is { Table: "general_requests", Column: "amount", Value: "1234.5678 SAR" });
        Assert.Equal(["12"], await ScalarListAsync(db, $"SELECT max(version)::text FROM {Schema}.schema_migrations"));
    }

    [Fact]
    public async Task The_zero_amount_trigger_of_0011_and_the_frozen_currency_survive_the_column_change()
    {
        await using var db = await PostgresFixture.CreateAsync(Ct);
        await InstallTenantThroughAsync(db, "before", 11);
        await SeedBeforeAsync(db);
        await db.Migrator.ApplyAsync(db.AppRole, TextWriter.Null, Ct);
        Assert.Equal(1L, await CountAsync(db, $"SELECT count(*) FROM pg_trigger WHERE tgrelid = '{Schema}.approval_request_steps'::regclass AND tgname = 'approval_step_zero_amount' AND tgenabled = 'O'"));

        const string pending =
            $"""
            INSERT INTO {Schema}.approval_requests (tenant_id, id, document_type, document_id, document_ref, unit_id, amount, currency, requested_by, requested_at, route_id, route_version, status)
                SELECT tenant_id, '00000000-0000-0000-0000-0000000000a1', document_type, gen_random_uuid(), 'open', scope_unit_id, 5, 'SAR', gen_random_uuid(), now(), id, 1, 'pending'
                FROM {Schema}.approval_routes
            """;
        await ExecuteAsync(db, pending);
        var zero = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(db,
            $"""
            INSERT INTO {Schema}.approval_request_steps (tenant_id, request_id, step_no, name, role_code, min_amount, currency, status, acted_by, acted_at, approved_amount)
                SELECT tenant_id, id, 1, 'review', 'approver', 0, 'SAR', 'approved', gen_random_uuid(), now(), 0 FROM {Schema}.approval_requests WHERE id = '00000000-0000-0000-0000-0000000000a1'
            """));
        Assert.Contains("zero approved amount", zero.MessageText, StringComparison.Ordinal);

        var currency = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(db,
            $"UPDATE {Schema}.approval_requests SET status = 'returned', currency = 'USD' WHERE id = '00000000-0000-0000-0000-0000000000a1'"));
        Assert.Equal("23514", currency.SqlState);
        await ExecuteAsync(db, $"UPDATE {Schema}.approval_requests SET status = 'returned' WHERE id = '00000000-0000-0000-0000-0000000000a1'");
    }

    private static async Task SeedBeforeAsync(PostgresFixture db)
    {
        await ExecuteAsync(db,
            $"""
            SET search_path TO {Schema};
            INSERT INTO approval_routes (tenant_id, id, document_type, scope_unit_id, name, created_at, created_by)
                SELECT tenant_id, gen_random_uuid(), 'workflow.general_request', id, 'route', now(), 'user:test' FROM org_units;
            INSERT INTO approval_route_versions (tenant_id, route_id, version, effective_from, created_at, created_by)
                SELECT tenant_id, id, 1, now(), now(), 'user:test' FROM approval_routes;
            INSERT INTO approval_route_steps (tenant_id, route_id, version, step_no, name, role_code, min_amount, max_amount)
                SELECT tenant_id, id, 1, 1, 'review', 'approver', 0, 1500.50 FROM approval_routes;
            INSERT INTO approval_requests (tenant_id, id, document_type, document_id, document_ref, unit_id, amount,
                requested_by, requested_at, route_id, route_version, status, decided_at, approved_amount)
                SELECT tenant_id, gen_random_uuid(), document_type, gen_random_uuid(), 'memo', scope_unit_id,
                    123.45, gen_random_uuid(), now(), id, 1, 'approved', now(), 123.45 FROM approval_routes;
            INSERT INTO approval_request_steps (tenant_id, request_id, step_no, name, role_code, min_amount, max_amount, status, acted_by, acted_at, approved_amount)
                SELECT tenant_id, id, 1, 'review', 'approver', 0, 1500.50, 'approved', gen_random_uuid(), now(), 123.45 FROM approval_requests;
            INSERT INTO general_requests (tenant_id, id, unit_id, subject, amount, created_by, created_at)
                SELECT tenant_id, gen_random_uuid(), id, 'memo', 99.99, gen_random_uuid(), now() FROM org_units;
            """);
    }

    private sealed record ColumnShape(string Table, string Column, int Precision, int Scale);

    private sealed record CurrencyColumn(string Table, string Type, int? Length, string Nullable, string? Default);

    private static async Task<List<ColumnShape>> ColumnShapesAsync(PostgresFixture db, IEnumerable<string> tables)
    {
        await using var cmd = db.Admin.CreateCommand(
            "SELECT table_name, column_name, numeric_precision, numeric_scale FROM information_schema.columns WHERE table_schema = @s AND table_name = ANY(@t) AND data_type = 'numeric' ORDER BY 1, 2");
        cmd.Parameters.AddWithValue("s", Schema);
        cmd.Parameters.AddWithValue("t", tables.ToArray());
        await using var r = await cmd.ExecuteReaderAsync(Ct);
        var list = new List<ColumnShape>();
        while (await r.ReadAsync(Ct))
        {
            list.Add(new ColumnShape(r.GetString(0), r.GetString(1), r.GetInt32(2), r.GetInt32(3)));
        }

        return list;
    }

    private static async Task<List<CurrencyColumn>> CurrencyColumnsAsync(PostgresFixture db)
    {
        await using var cmd = db.Admin.CreateCommand(
            "SELECT table_name, data_type, character_maximum_length, is_nullable, column_default FROM information_schema.columns WHERE table_schema = @s AND column_name = 'currency' ORDER BY 1");
        cmd.Parameters.AddWithValue("s", Schema);
        await using var r = await cmd.ExecuteReaderAsync(Ct);
        var list = new List<CurrencyColumn>();
        while (await r.ReadAsync(Ct))
        {
            list.Add(new CurrencyColumn(r.GetString(0), r.GetString(1), r.IsDBNull(2) ? null : r.GetInt32(2), r.GetString(3), r.IsDBNull(4) ? null : r.GetString(4)));
        }

        return list;
    }

    private static async Task<List<string>> ScalarListAsync(PostgresFixture db, string sql)
    {
        await using var cmd = db.Admin.CreateCommand(sql);
        await using var r = await cmd.ExecuteReaderAsync(Ct);
        var list = new List<string>();
        while (await r.ReadAsync(Ct))
        {
            list.Add(r.GetString(0).Trim());
        }

        return list;
    }

    private static async Task<long> CountAsync(PostgresFixture db, string sql)
    {
        await using var cmd = db.Admin.CreateCommand(sql);
        return Assert.IsType<long>(await cmd.ExecuteScalarAsync(Ct));
    }

    private static async Task ExecuteAsync(PostgresFixture db, string sql)
    {
        await using var cmd = db.Admin.CreateCommand(sql);
        await cmd.ExecuteNonQueryAsync(Ct);
    }

    /// <summary>A tenant as an older build left it: migrations 1..<paramref name="through"/> applied, the later ones not.</summary>
    private static async Task InstallTenantThroughAsync(PostgresFixture db, string code, int through)
    {
        var schema = Identifiers.Quote("t_" + code);
        await using var connection = await db.Admin.OpenConnectionAsync(Ct);
        await using var tx = await connection.BeginTransactionAsync(Ct);
        await using (var create = new NpgsqlCommand($"""
            INSERT INTO platform.tenants (id, code, host, schema_name, display_name)
                VALUES (@id, @code, @code || '.estr.test', 't_' || @code, @code);
            CREATE SCHEMA {schema};
            SET LOCAL search_path TO {schema};
            SELECT set_config('app.tenant_id', @id::text, true), set_config('app.user_id', 'system', true);
            CREATE TABLE schema_migrations (version integer PRIMARY KEY, name text NOT NULL, checksum char(64) NOT NULL,
                applied_at timestamptz NOT NULL DEFAULT now());
            """, connection, tx))
        {
            create.Parameters.AddWithValue("id", Guid.NewGuid());
            create.Parameters.AddWithValue("code", code);
            await create.ExecuteNonQueryAsync(Ct);
        }

        foreach (var script in SchemaMigrator.Scripts("tenant").Where(s => s.Version <= through))
        {
            await using var ddl = new NpgsqlCommand(script.Sql, connection, tx);
            await ddl.ExecuteNonQueryAsync(Ct);
            await using var record = new NpgsqlCommand("INSERT INTO schema_migrations (version, name, checksum) VALUES (@v, @n, @c)", connection, tx);
            record.Parameters.AddWithValue("v", script.Version);
            record.Parameters.AddWithValue("n", script.Name);
            record.Parameters.AddWithValue("c", script.Checksum);
            await record.ExecuteNonQueryAsync(Ct);
        }

        await using var head = new NpgsqlCommand(
            "INSERT INTO audit_chain_head (tenant_id, last_seq, last_hash) VALUES (current_setting('app.tenant_id')::uuid, 0, @genesis)", connection, tx);
        head.Parameters.AddWithValue("genesis", AuditChain.Genesis);
        await head.ExecuteNonQueryAsync(Ct);
        await tx.CommitAsync(Ct);
    }
}
