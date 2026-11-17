using Npgsql;

namespace Estr.IntegrationTests;

/// <summary>
/// Phase 0 spike «العزل»: write skew on a real PostgreSQL (target-architecture §9.4). A budget line of 100.00 and two requests of
/// 60.00 each, interleaved deterministically on two connections. Results are recorded in docs/adr/ADR-016-isolation-spike.md.
/// </summary>
public sealed class WriteSkewSpikeTests(DatabaseFixture fx, ITestOutputHelper output)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<string> FreshSchemaAsync()
    {
        var schema = "spike_" + Guid.NewGuid().ToString("N")[..8];
        await using var cmd = fx.Pg.Admin.CreateCommand(
            $"CREATE SCHEMA {schema}; " +
            $"CREATE TABLE {schema}.budget_line (id int PRIMARY KEY, budget numeric(19,4) NOT NULL, committed numeric(19,4) NOT NULL DEFAULT 0); " +
            $"CREATE TABLE {schema}.commitment (id serial PRIMARY KEY, line_id int NOT NULL, amount numeric(19,4) NOT NULL); " +
            $"INSERT INTO {schema}.budget_line (id, budget) VALUES (1, 100.00);");
        await cmd.ExecuteNonQueryAsync(Ct);
        return schema;
    }

    private async Task<decimal> TotalCommittedAsync(string schema)
    {
        await using var cmd = fx.Pg.Admin.CreateCommand($"SELECT COALESCE(sum(amount), 0) FROM {schema}.commitment");
        return (decimal)(await cmd.ExecuteScalarAsync(Ct))!;
    }

    private static async Task<decimal> ScalarAsync(NpgsqlConnection c, NpgsqlTransaction t, string sql)
    {
        await using var cmd = new NpgsqlCommand(sql, c, t);
        return (decimal)(await cmd.ExecuteScalarAsync(Ct))!;
    }

    private static async Task ExecAsync(NpgsqlConnection c, NpgsqlTransaction t, string sql)
    {
        await using var cmd = new NpgsqlCommand(sql, c, t);
        await cmd.ExecuteNonQueryAsync(Ct);
    }

    [Fact]
    public async Task Read_committed_check_then_insert_overspends_the_budget()
    {
        var s = await FreshSchemaAsync();
        await using var c1 = await fx.Pg.Admin.OpenConnectionAsync(Ct);
        await using var c2 = await fx.Pg.Admin.OpenConnectionAsync(Ct);
        await using var t1 = await c1.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, Ct);
        await using var t2 = await c2.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, Ct);
        var sql = $"SELECT b.budget - COALESCE((SELECT sum(amount) FROM {s}.commitment WHERE line_id = 1), 0) FROM {s}.budget_line b WHERE id = 1";

        var seen1 = await ScalarAsync(c1, t1, sql);
        var seen2 = await ScalarAsync(c2, t2, sql);
        if (seen1 >= 60m)
        {
            await ExecAsync(c1, t1, $"INSERT INTO {s}.commitment (line_id, amount) VALUES (1, 60.00)");
        }

        if (seen2 >= 60m)
        {
            await ExecAsync(c2, t2, $"INSERT INTO {s}.commitment (line_id, amount) VALUES (1, 60.00)");
        }

        await t1.CommitAsync(Ct);
        await t2.CommitAsync(Ct);
        var total = await TotalCommittedAsync(s);
        output.WriteLine($"naive READ COMMITTED: both saw {seen1}/{seen2}, committed total {total} against budget 100.00");
        Assert.Equal(120.00m, total); // the hazard is real: this is why the rule below exists
    }

    [Fact]
    public async Task Locked_commitment_row_refuses_the_second_request()
    {
        var s = await FreshSchemaAsync();
        await using var c1 = await fx.Pg.Admin.OpenConnectionAsync(Ct);
        await using var c2 = await fx.Pg.Admin.OpenConnectionAsync(Ct);
        await using var t1 = await c1.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, Ct);
        await using var t2 = await c2.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, Ct);
        var lockSql = $"SELECT budget - committed FROM {s}.budget_line WHERE id = 1 FOR UPDATE";

        var seen1 = await ScalarAsync(c1, t1, lockSql);
        Assert.Equal(100.00m, seen1);
        await ExecAsync(c1, t1, $"UPDATE {s}.budget_line SET committed = committed + 60.00 WHERE id = 1; INSERT INTO {s}.commitment (line_id, amount) VALUES (1, 60.00)");

        var second = ScalarAsync(c2, t2, lockSql); // blocks on the row lock
        await Task.Delay(400, Ct);
        Assert.False(second.IsCompleted, "the second request must wait for the first");
        await t1.CommitAsync(Ct);
        var seen2 = await second;
        var refused = seen2 < 60m;
        await t2.RollbackAsync(Ct);

        var total = await TotalCommittedAsync(s);
        output.WriteLine($"SELECT … FOR UPDATE: first saw {seen1}, second waited then saw {seen2}, refused={refused}, committed total {total}");
        Assert.Equal(40.00m, seen2);
        Assert.True(refused);
        Assert.Equal(60.00m, total);
    }

    [Fact]
    public async Task Serializable_aborts_one_of_the_two_with_40001()
    {
        var s = await FreshSchemaAsync();
        await using var c1 = await fx.Pg.Admin.OpenConnectionAsync(Ct);
        await using var c2 = await fx.Pg.Admin.OpenConnectionAsync(Ct);
        await using var t1 = await c1.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, Ct);
        await using var t2 = await c2.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, Ct);
        var sql = $"SELECT b.budget - COALESCE((SELECT sum(amount) FROM {s}.commitment WHERE line_id = 1), 0) FROM {s}.budget_line b WHERE id = 1";

        await ScalarAsync(c1, t1, sql);
        await ScalarAsync(c2, t2, sql);
        await ExecAsync(c1, t1, $"INSERT INTO {s}.commitment (line_id, amount) VALUES (1, 60.00)");
        await ExecAsync(c2, t2, $"INSERT INTO {s}.commitment (line_id, amount) VALUES (1, 60.00)");
        await t1.CommitAsync(Ct);
        var ex = await Assert.ThrowsAsync<PostgresException>(() => t2.CommitAsync(Ct));
        var total = await TotalCommittedAsync(s);
        output.WriteLine($"SERIALIZABLE: second commit failed with {ex.SqlState}; committed total {total}");
        Assert.Equal(PostgresErrorCodes.SerializationFailure, ex.SqlState);
        Assert.Equal(60.00m, total);
    }
}
