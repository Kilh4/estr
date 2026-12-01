using System.Diagnostics;
using System.Globalization;

namespace Estr.IntegrationTests;

/// <summary>Carries messages between a site and the centre. Nothing else connects them: a "disconnected" site is one nobody drives.</summary>
public static class SyncSpikeDriver
{
    /// <summary>
    /// Sends every pending operation of the site in seq order. The outbox honours each outcome: acked when the centre stored the operation,
    /// refused when the centre refused that delivery (seq_reused, idempotency_key_reused, operation_id_conflict); a refused row is never resent,
    /// and its written reason reaches the local document through <see cref="PullAsync"/>.
    /// </summary>
    public static async Task<IReadOnlyList<ReceiveOutcome>> PushAsync(SyncSite site, SyncCentre centre, DateTimeOffset now, CancellationToken ct)
    {
        var pending = await site.PendingAsync(int.MaxValue, ct);
        var outcomes = new List<ReceiveOutcome>();
        foreach (var op in pending)
        {
            outcomes.Add(await centre.ReceiveAsync(op, now, ct));
        }

        await site.MarkStatusAsync(outcomes.Where(o => o.Stored).Select(o => o.Own.OperationId), "acked", ct);
        await site.MarkStatusAsync(outcomes.Where(o => !o.Stored).Select(o => o.Own.OperationId), "refused", ct);
        return outcomes;
    }

    /// <summary>Delivers the centre's verdicts for one site and applies them locally. Returns how many changed the site.</summary>
    public static async Task<int> PullAsync(SyncSite site, SyncCentre centre, CancellationToken ct)
    {
        var results = await centre.PullResultsAsync(site.SiteId, ct);
        var applied = 0;
        foreach (var r in results)
        {
            applied += await site.ApplyResultAsync(r, ct) ? 1 : 0;
        }

        await centre.MarkDeliveredAsync(results.Select(r => r.MessageId), ct);
        return applied;
    }

    /// <summary>Elapsed time in microseconds. Whole numbers only: the analyzers ban binary floating point everywhere, tests included.</summary>
    public static long Micros(Stopwatch sw) => sw.ElapsedTicks * 1_000_000 / Stopwatch.Frequency;

    public static long Percentile(IReadOnlyList<long> values, int percent)
    {
        var sorted = values.Order().ToArray();
        return sorted.Length == 0 ? 0 : sorted[Math.Clamp((sorted.Length * percent + 99) / 100 - 1, 0, sorted.Length - 1)];
    }

    public static string Ms(long micros) => (micros / 1000m).ToString("F1", CultureInfo.InvariantCulture);

    public static string Rate(long count, long micros) => (count * 1_000_000m / Math.Max(micros, 1)).ToString("F0", CultureInfo.InvariantCulture);
}

/// <summary>Shared setup for the spike tests: a fresh centre and two sites, seeding helpers, and the one-line result log.</summary>
public abstract class SyncSpikeTestBase(SyncSpikeCluster cluster, ITestOutputHelper output)
{
    protected static readonly DateTimeOffset T0 = new(2026, 11, 25, 8, 0, 0, TimeSpan.Zero);

    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    protected SyncSpikeCluster Cluster => cluster;

    protected Task<SyncWorld> NewWorldAsync() => cluster.NewWorldAsync(Ct);

    protected void Log(string scenario, string line) => output.WriteLine($"[sync-spike] {scenario}: {line} (PostgreSQL {cluster.ServerVersion}, {cluster.Mode})");

    protected static Task SeedBudgetAsync(SyncWorld w, Guid record, decimal limit) =>
        w.Centre.ExecAsync("INSERT INTO budget_line (record_id, limit_amount) VALUES (@r, @l)", Ct, ("r", record), ("l", limit));

    protected static Task SeedStockAsync(SyncWorld w, string item, decimal qty) =>
        w.Centre.ExecAsync(
            "INSERT INTO stock_balance VALUES (@i, @q); INSERT INTO stock_move (item, qty, kind) VALUES (@i, @q, 'opening')", Ct, ("i", item), ("q", qty));

    protected static Task SeedPeriodAsync(SyncWorld w, string period, bool closed) =>
        w.Centre.ExecAsync("INSERT INTO fiscal_period VALUES (@p, @c)", Ct, ("p", period), ("c", closed));

    protected static Task<T> CentreScalarAsync<T>(SyncWorld w, string sql, params (string Name, object? Value)[] args) => w.Centre.ScalarAsync<T>(sql, Ct, args);

    protected static async Task<T> SiteScalarAsync<T>(SyncSite site, string sql, params (string Name, object? Value)[] args)
    {
        await using var cmd = site.Db.CreateCommand(sql);
        foreach (var (name, value) in args)
        {
            cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        var v = await cmd.ExecuteScalarAsync(Ct);
        return typeof(T) == typeof(decimal) ? (T)(object)Convert.ToDecimal(v, CultureInfo.InvariantCulture) : (T)v!;
    }

    protected static async Task SiteExecAsync(SyncSite site, string sql, params (string Name, object? Value)[] args)
    {
        await using var cmd = site.Db.CreateCommand(sql);
        foreach (var (name, value) in args)
        {
            cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        await cmd.ExecuteNonQueryAsync(Ct);
    }

    /// <summary>Waits for a condition, not for time: polls pg_stat_activity until the expected number of centre backends wait on a lock. Fails after 30 s.</summary>
    protected static async Task<long> WaitForLockWaitersAsync(SyncWorld w, long expected)
    {
        var guard = Stopwatch.StartNew(); // CI guard only; the loop exits on the condition
        while (true)
        {
            var n = await w.Centre.ScalarAsync<long>(
                "SELECT count(*) FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock' AND state = 'active'", Ct);
            if (n >= expected)
            {
                return n;
            }

            Assert.True(guard.Elapsed < TimeSpan.FromSeconds(30), $"only {n} of {expected} backends reached the lock");
            await Task.Delay(10, Ct);
        }
    }

    /// <summary>An open centre transaction that holds a row lock until it is committed: the deterministic way to make several appliers overlap.</summary>
    protected static async Task<(Npgsql.NpgsqlConnection Conn, Npgsql.NpgsqlTransaction Tx)> HoldAsync(SyncWorld w, string lockSql, params (string Name, object? Value)[] args)
    {
        var conn = await w.CentreSource.OpenConnectionAsync(Ct);
        var tx = await conn.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, Ct);
        await using var cmd = new Npgsql.NpgsqlCommand(lockSql, conn, tx);
        foreach (var (name, value) in args)
        {
            cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        await cmd.ExecuteNonQueryAsync(Ct);
        return (conn, tx);
    }

    protected static async Task ReleaseAsync((Npgsql.NpgsqlConnection Conn, Npgsql.NpgsqlTransaction Tx) hold)
    {
        await hold.Tx.CommitAsync(Ct);
        await hold.Tx.DisposeAsync();
        await hold.Conn.DisposeAsync();
    }
}
