using Npgsql;

namespace Estr.IntegrationTests;

/// <summary>
/// Money and limits across sites (ADR-016 rules applied to sync): deltas never overwrite, a hard limit is decided under a locked row at the centre,
/// and two real concurrent appliers cannot overspend. The concurrent tests assert what holds in every order; none depends on who wins.
/// </summary>
[Collection(SyncSpikeSharedCluster.Name)]
public sealed class SyncSpikeLimitsTests(SyncSpikeCluster cluster, ITestOutputHelper output) : SyncSpikeTestBase(cluster, output)
{
    [Fact]
    public async Task L1_money_is_merged_as_deltas_never_last_writer_wins_and_overwrite_or_downgrade_attempts_are_refused()
    {
        await using var w = await NewWorldAsync();
        var line = Guid.CreateVersion7();
        await SeedBudgetAsync(w, line, 1000m);
        var a = await w.A.RecordAsync("commitment.add", line, new { amount = 100m }, T0.AddHours(1), Ct);
        var b = await w.B.RecordAsync("commitment.add", line, new { amount = 250m }, T0.AddHours(2), Ct);
        var downgrade = await w.A.RecordAsync("commitment.add", line, new { amount = 5000m }, T0.AddHours(3), Ct);
        var overwrite = new SyncOperation(Guid.CreateVersion7(), "site-b", 2, "commitment.set_total", line, "{\"amount\": 1}", [], "none", "accept", 3, T0.AddHours(4));

        await w.Centre.ReceiveAsync(b, T0, Ct);
        await w.Centre.ReceiveAsync(a, T0, Ct);
        var downgraded = await w.Centre.ReceiveAsync(downgrade with { MergePolicy = SyncSpikeRegistry.Accept, DependencyCheck = "none" }, T0, Ct);
        var overwritten = await w.Centre.ReceiveAsync(overwrite, T0, Ct);
        var committed = await CentreScalarAsync<decimal>(w, "SELECT committed FROM budget_line WHERE record_id = @r", ("r", line));

        // the baseline the rule forbids, measured: each site sends its absolute view and the later created_at wins
        var views = new[] { (Site: "A", At: a.CreatedAt, Total: 100m), (Site: "B", At: b.CreatedAt, Total: 250m) };
        var lww = views.OrderBy(v => v.At).Last().Total;
        Log("L1 money no LWW", $"delta merge committed {committed} (100 + 250); last-writer-wins baseline would hold {lww}, silently losing {committed - lww}; " +
            $"policy downgrade -> {downgraded.Own.Outcome}/{downgraded.Own.ReasonCode}; absolute overwrite kind -> {overwritten.Own.Outcome}/{overwritten.Own.ReasonCode}");

        Assert.Equal(350m, committed);
        Assert.Equal(250m, lww);
        Assert.Equal("policy_mismatch", downgraded.Own.ReasonCode);
        Assert.Equal("kind_not_registered", overwritten.Own.ReasonCode);
        Assert.Equal(2, await CentreScalarAsync<long>(w, "SELECT count(*) FROM commitment"));
    }

    [Fact]
    public async Task L2_two_sites_hit_one_budget_line_under_a_held_row_lock_exactly_one_is_accepted()
    {
        await using var w = await NewWorldAsync();
        var line = Guid.CreateVersion7();
        await SeedBudgetAsync(w, line, 100m);
        var a = await w.A.RecordAsync("commitment.add", line, new { amount = 60m }, T0, Ct);
        var b = await w.B.RecordAsync("commitment.add", line, new { amount = 60m }, T0, Ct);

        await using var blocker = await w.CentreSource.OpenConnectionAsync(Ct);
        await using var tx = await blocker.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, Ct);
        await using (var hold = new NpgsqlCommand("SELECT 1 FROM budget_line WHERE record_id = @r FOR UPDATE", blocker, tx))
        {
            hold.Parameters.AddWithValue("r", line);
            await hold.ExecuteScalarAsync(Ct);
        }

        var taskA = w.Centre.ReceiveAsync(a, T0, Ct);
        var taskB = w.Centre.ReceiveAsync(b, T0, Ct);
        var waiting = await WaitForLockWaitersAsync(w, 2);
        await tx.CommitAsync(Ct);
        var results = await Task.WhenAll(taskA, taskB);

        var outcomes = results.Select(r => r.Own.Outcome).Order().ToArray();
        var committed = await CentreScalarAsync<decimal>(w, "SELECT committed FROM budget_line");
        var sum = await CentreScalarAsync<decimal>(w, "SELECT COALESCE(sum(amount), 0) FROM commitment");
        var reason = results.Select(r => r.Own).Single(r => r.Outcome == CentreResult.Rejected);
        Log("L2 concurrent budget", $"{waiting} backends were blocked on the budget row at the same time; outcomes [{string.Join(',', outcomes)}], reason {reason.ReasonCode}, committed {committed}, commitment rows sum {sum} against limit 100");

        Assert.Equal(2, waiting);
        Assert.Equal([CentreResult.Committed, CentreResult.Rejected], outcomes);
        Assert.Equal("budget_exceeded", reason.ReasonCode);
        Assert.Equal(60m, committed);
        Assert.Equal(committed, sum);
    }

    [Fact]
    public async Task L3_two_sites_issue_the_same_stock_concurrently_one_is_compensated_and_the_book_never_goes_negative()
    {
        await using var w = await NewWorldAsync();
        await SeedStockAsync(w, "cement", 10m);
        var a = await w.A.RecordAsync("stock.issue", Guid.CreateVersion7(), new { item = "cement", qty = 8m }, T0, Ct);
        var b = await w.B.RecordAsync("stock.issue", Guid.CreateVersion7(), new { item = "cement", qty = 8m }, T0, Ct);

        await using var blocker = await w.CentreSource.OpenConnectionAsync(Ct);
        await using var tx = await blocker.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, Ct);
        await using (var hold = new NpgsqlCommand("SELECT 1 FROM stock_balance WHERE item = 'cement' FOR UPDATE", blocker, tx))
        {
            await hold.ExecuteScalarAsync(Ct);
        }

        var taskA = w.Centre.ReceiveAsync(a, T0, Ct);
        var taskB = w.Centre.ReceiveAsync(b, T0, Ct);
        var waiting = await WaitForLockWaitersAsync(w, 2);
        await tx.CommitAsync(Ct);
        var results = await Task.WhenAll(taskA, taskB);

        var outcomes = results.Select(r => r.Own.Outcome).Order().ToArray();
        var balance = await CentreScalarAsync<decimal>(w, "SELECT qty FROM stock_balance WHERE item = 'cement'");
        var moves = await CentreScalarAsync<decimal>(w, "SELECT sum(qty) FROM stock_move WHERE item = 'cement'");
        Log("L3 concurrent stock", $"{waiting} backends blocked on the stock row; outcomes [{string.Join(',', outcomes)}], balance {balance}, sum of moves {moves}");

        Assert.Equal(2, waiting);
        Assert.Equal([CentreResult.Committed, CentreResult.Compensated], outcomes);
        Assert.Equal(0m, balance);
        Assert.Equal(balance, moves);
    }

    [Fact]
    public async Task L4_control_a_check_then_insert_without_the_row_lock_overspends_which_is_why_the_centre_locks()
    {
        await using var w = await NewWorldAsync();
        var line = Guid.CreateVersion7();
        await SeedBudgetAsync(w, line, 100m);
        await using var c1 = await w.CentreSource.OpenConnectionAsync(Ct);
        await using var c2 = await w.CentreSource.OpenConnectionAsync(Ct);
        await using var t1 = await c1.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, Ct);
        await using var t2 = await c2.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, Ct);
        const string available = "SELECT b.limit_amount - COALESCE((SELECT sum(amount) FROM commitment WHERE record_id = b.record_id), 0) FROM budget_line b";

        var seen1 = await ScalarAsync(c1, t1, available);
        var seen2 = await ScalarAsync(c2, t2, available);
        foreach (var (conn, tx, seen) in new[] { (c1, t1, seen1), (c2, t2, seen2) })
        {
            if (seen >= 60m)
            {
                await using var ins = new NpgsqlCommand("INSERT INTO commitment VALUES (@o, @r, 'site-x', 60)", conn, tx);
                ins.Parameters.AddWithValue("o", Guid.CreateVersion7());
                ins.Parameters.AddWithValue("r", line);
                await ins.ExecuteNonQueryAsync(Ct);
            }
        }

        await t1.CommitAsync(Ct);
        await t2.CommitAsync(Ct);
        var total = await CentreScalarAsync<decimal>(w, "SELECT sum(amount) FROM commitment");
        Log("L4 control", $"unlocked check-then-insert: both saw {seen1}/{seen2}, committed total {total} against limit 100 (the same hazard as ADR-016 M1)");

        Assert.Equal(120m, total);
    }

    private static async Task<decimal> ScalarAsync(NpgsqlConnection c, NpgsqlTransaction t, string sql)
    {
        await using var cmd = new NpgsqlCommand(sql, c, t);
        return (decimal)(await cmd.ExecuteScalarAsync(Ct))!;
    }

    [Fact]
    public async Task L5_a_drain_racing_another_site_on_the_same_two_lines_in_opposite_order_never_deadlocks_and_loses_nothing()
    {
        const int rounds = 5;
        await using var w = await NewWorldAsync();
        var waited = new List<long>();
        for (var round = 0; round < rounds; round++)
        {
            var r1 = Guid.CreateVersion7();
            var r2 = Guid.CreateVersion7();
            await SeedBudgetAsync(w, r1, 1000m);
            await SeedBudgetAsync(w, r2, 1000m);
            var a1 = await w.A.RecordAsync("time.entry", Guid.CreateVersion7(), new { hours = 1m }, T0, Ct);
            var a2 = await w.A.RecordAsync("commitment.add", r1, new { amount = 10m }, T0, Ct);
            var a3 = await w.A.RecordAsync("commitment.add", r2, new { amount = 10m }, T0, Ct);
            var b1 = await w.B.RecordAsync("time.entry", Guid.CreateVersion7(), new { hours = 1m }, T0, Ct);
            var b2 = await w.B.RecordAsync("commitment.add", r2, new { amount = 10m }, T0, Ct);
            var b3 = await w.B.RecordAsync("commitment.add", r1, new { amount = 10m }, T0, Ct);
            foreach (var gap in new[] { a2, a3, b2, b3 })
            {
                Assert.Equal("gap", (await w.Centre.ReceiveAsync(gap, T0, Ct)).Own.ReasonCode);
            }

            // both heads block on the committed_seq counter, then both drains run at once: A locks R1 then R2, B locks R2 then R1
            var counter = await HoldAsync(w, "SELECT 1 FROM centre_counter FOR UPDATE");
            var ta = w.Centre.ReceiveAsync(a1, T0, Ct);
            var tb = w.Centre.ReceiveAsync(b1, T0, Ct);
            waited.Add(await WaitForLockWaitersAsync(w, 2));
            await ReleaseAsync(counter);
            await Task.WhenAll(ta, tb); // a surfaced 40P01 or an exhausted retry would throw here

            Assert.Equal(20m, await CentreScalarAsync<decimal>(w, "SELECT committed FROM budget_line WHERE record_id = @r", ("r", r1)));
            Assert.Equal(20m, await CentreScalarAsync<decimal>(w, "SELECT committed FROM budget_line WHERE record_id = @r", ("r", r2)));
        }

        var committed = await CentreScalarAsync<long>(w, "SELECT count(*) FROM inbox WHERE outcome = 'committed'");
        var effects = await CentreScalarAsync<long>(w, "SELECT count(*) FROM effect_ledger");
        var retryItems = await CentreScalarAsync<long>(w, "SELECT count(*) FROM exception_item WHERE kind = 'retry_exhausted'");
        Log("L5 drain vs drain, opposite line order", $"{rounds} rounds, appliers blocked together per round [{string.Join(',', waited)}]; committed {committed} of {rounds * 6}, effects {effects}, " +
            $"40P01/40001 retries {w.Centre.Retries}, retry exceptions {retryItems}, longest single-operation transaction {SyncSpikeDriver.Ms(w.Centre.MaxStepMicros)} ms");

        Assert.All(waited, n => Assert.Equal(2, n));
        Assert.Equal(rounds * 6, committed);
        Assert.Equal(rounds * 6, effects);
        Assert.Equal(0, w.Centre.Retries); // one domain row per transaction: no cycle can form, so nothing to retry
        Assert.Equal(0, retryItems);
    }

    [Fact]
    public async Task L5c_control_one_transaction_locking_two_lines_against_another_in_the_opposite_order_deadlocks_which_is_why_the_centre_judges_one_op_per_transaction()
    {
        await using var w = await NewWorldAsync();
        var r1 = Guid.CreateVersion7();
        var r2 = Guid.CreateVersion7();
        await SeedBudgetAsync(w, r1, 1000m);
        await SeedBudgetAsync(w, r2, 1000m);
        var first = await HoldAsync(w, "UPDATE budget_line SET committed = committed + 10 WHERE record_id = @r", ("r", r1));
        var second = await HoldAsync(w, "UPDATE budget_line SET committed = committed + 10 WHERE record_id = @r", ("r", r2));
        var t1 = TryAsync(first, r2);
        await WaitForLockWaitersAsync(w, 1);
        var t2 = TryAsync(second, r1);
        var errors = await Task.WhenAll(t1, t2);
        foreach (var h in new[] { first, second })
        {
            await h.Tx.DisposeAsync();
            await h.Conn.DisposeAsync();
        }

        Log("L5c control", $"two transactions, R1 then R2 against R2 then R1 (the old multi-operation drain): SQLSTATE [{string.Join(',', errors.Select(e => e ?? "ok"))}]");

        Assert.Single(errors, e => e == PostgresErrorCodes.DeadlockDetected);
        Assert.Single(errors, e => e is null);
    }

    private static async Task<string?> TryAsync((NpgsqlConnection Conn, NpgsqlTransaction Tx) hold, Guid line)
    {
        try
        {
            await using var cmd = new NpgsqlCommand("UPDATE budget_line SET committed = committed + 10 WHERE record_id = @r", hold.Conn, hold.Tx);
            cmd.Parameters.AddWithValue("r", line);
            await cmd.ExecuteNonQueryAsync(Ct);
            await hold.Tx.CommitAsync(Ct);
            return null;
        }
        catch (PostgresException e)
        {
            return e.SqlState;
        }
    }
}
