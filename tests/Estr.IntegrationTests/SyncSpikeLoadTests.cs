using System.Collections.Concurrent;
using System.Diagnostics;

namespace Estr.IntegrationTests;

/// <summary>
/// Volume and contention: a site offline for three days returning with 5,014 operations of every class, and 30 simulated sites applying at once.
/// The numbers are logged for the ADR; the assertions are the invariants (no loss, no duplicate, no overspend, every verdict right), never a speed.
/// </summary>
[Collection(SyncSpikeSharedCluster.Name)]
public sealed class SyncSpikeLoadTests(SyncSpikeCluster cluster, ITestOutputHelper output) : SyncSpikeTestBase(cluster, output)
{
    private const int OfflineOps = 5000;
    private const int MixedOps = 14;
    private const int BatchSize = 500;

    [Fact]
    public async Task O1_a_site_offline_for_three_days_returns_with_5014_mixed_operations_parked_rejected_compensated_correct_no_loss_no_duplicate()
    {
        await using var w = await NewWorldAsync();
        var world = await SeedOfflineWorldAsync(w);
        var offline = await RecordOfflineOpsAsync(w, world);
        Assert.Equal(OfflineOps + MixedOps, offline.Count);

        // day 3: A returns. Hostile delivery: shuffled batches, a lost-ack replay of a whole batch and part of another.
        var delivery = Deliver(offline);
        var latencies = new List<long>();
        var duplicates = 0;
        var clock = Stopwatch.StartNew();
        foreach (var op in delivery)
        {
            var sw = Stopwatch.StartNew();
            var outcome = await w.Centre.ReceiveAsync(op, T0.AddDays(3), Ct);
            latencies.Add(SyncSpikeDriver.Micros(sw));
            duplicates += outcome.Duplicate ? 1 : 0;
        }

        var micros = SyncSpikeDriver.Micros(clock);
        await w.A.MarkAckedAsync(offline.Select(o => o.OperationId), Ct);
        var day3 = await OutcomeCountsAsync(w);
        var day3Waits = await CentreScalarAsync<string>(w, "SELECT string_agg(reason_code, ',' ORDER BY seq) FROM inbox WHERE site_id = 'site-a' AND parked_kind = 'wait'");

        // resolution: B sends the dispatch the parked receipt waits for; the centre renews A's authority and re-evaluates (the held tail drains, one transaction each)
        await SyncSpikeDriver.PushAsync(w.B, w.Centre, T0.AddDays(3), Ct);
        await w.Centre.ExecAsync("UPDATE authority SET expires_at = @e WHERE site_id = 'site-a'", Ct, ("e", T0.AddDays(30)));
        var drainClock = Stopwatch.StartNew();
        var drained = await w.Centre.ReevaluateParkedAsync(T0.AddDays(3), Ct);
        var drainMicros = SyncSpikeDriver.Micros(drainClock);
        var final = await OutcomeCountsAsync(w);

        var pending = await CentreScalarAsync<long>(w, "SELECT count(*) FROM outbound_result WHERE site_id = 'site-a' AND NOT delivered");
        var applied = await SyncSpikeDriver.PullAsync(w.A, w.Centre, Ct);
        var appliedAgain = await SyncSpikeDriver.PullAsync(w.A, w.Centre, Ct);
        var mismatches = await SiteCentreMismatchesAsync(w);

        var site = await w.A.OutboxDigestAsync(Ct);
        var centre = await w.Centre.InboxDigestAsync("site-a", Ct);
        var timeRows = await CentreScalarAsync<long>(w, "SELECT count(*) FROM time_entry WHERE site_id = 'site-a'");
        var commitmentRows = await CentreScalarAsync<long>(w, "SELECT count(*) FROM commitment WHERE site_id = 'site-a'");
        var transferRows = await CentreScalarAsync<long>(w, "SELECT count(*) FROM transfer WHERE from_site = 'site-a'");
        var receipts = await CentreScalarAsync<long>(w, "SELECT count(*) FROM transfer_receipt WHERE site_id = 'site-a'");
        var payments = await CentreScalarAsync<string>(w, "SELECT string_agg(period, ',') FROM payment WHERE site_id = 'site-a'");
        var centreSum = await CentreScalarAsync<decimal>(w, "SELECT COALESCE(sum(amount), 0) FROM commitment WHERE site_id = 'site-a'");
        var siteSum = await SiteScalarAsync<decimal>(w.A, "SELECT COALESCE(sum(amount), 0) FROM local_doc WHERE kind = 'commitment.add' AND state = 'committed'");
        var steel = await CentreScalarAsync<decimal>(w, "SELECT qty FROM stock_balance WHERE item = 'steel'");
        var steelMoves = await CentreScalarAsync<decimal>(w, "SELECT sum(qty) FROM stock_move WHERE item = 'steel'");
        var siteSteel = await w.A.LocalStockAsync("steel", Ct);
        var effects = await CentreScalarAsync<long>(w, "SELECT count(*) FROM effect_ledger e JOIN inbox i USING (operation_id) WHERE i.site_id = 'site-a'");
        var outOfOrder = await CentreScalarAsync<long>(w,
            "SELECT count(*) FROM (SELECT committed_seq, lag(committed_seq) OVER (ORDER BY seq) p FROM inbox WHERE site_id = 'site-a' AND committed_seq IS NOT NULL AND operation_id <> @r) t WHERE committed_seq <= p",
            ("r", world.WaitingReceipt));
        var sizes = await CentreScalarAsync<string>(w,
            "SELECT string_agg(t || ' ' || n || ' rows ' || pg_size_pretty(pg_total_relation_size(t::regclass)), ', ' ORDER BY t) FROM (VALUES ('inbox', (SELECT count(*) FROM inbox)), " +
            "('outbound_result', (SELECT count(*) FROM outbound_result)), ('effect_ledger', (SELECT count(*) FROM effect_ledger)), ('rejection_log', (SELECT count(*) FROM rejection_log))) v(t, n)");
        Log("O1 three days offline, mixed",
            $"{offline.Count} ops over 72 h ({OfflineOps} accept-class + {MixedOps} mixed) delivered as {delivery.Count} messages ({duplicates} replays after lost acks, shuffled inside batches of {BatchSize}); " +
            $"after delivery on day 3: {day3} (waits: {day3Waits}); after the dispatch arrived and the authority was renewed: {final}; " +
            $"site outbox {site.Count}/{site.Hash[..12]} = centre inbox {centre.Count}/{centre.Hash[..12]}; effects time={timeRows} commitment={commitmentRows} transfer={transferRows} receipt={receipts} payment periods [{payments}] ledger={effects}; " +
            $"money site {siteSum} = centre {centreSum}; steel centre {steel} = sum of moves {steelMoves} = site after reconciliation {siteSteel}; committed_seq out of site order {outOfOrder} (the non-holding receipt excluded); " +
            $"verdicts waiting {pending}, applied at the site {applied}, on a second pull {appliedAgain}, site/centre state mismatches {mismatches}; " +
            $"apply {SyncSpikeDriver.Rate(delivery.Count, micros)} msg/s, p50 {SyncSpikeDriver.Ms(SyncSpikeDriver.Percentile(latencies, 50))} ms, p95 {SyncSpikeDriver.Ms(SyncSpikeDriver.Percentile(latencies, 95))} ms, " +
            $"max resequencer queue {w.Centre.MaxGapQueue}; held tail drained {drained.Count} verdicts in {SyncSpikeDriver.Ms(drainMicros)} ms, longest single-operation transaction {SyncSpikeDriver.Ms(w.Centre.MaxStepMicros)} ms; " +
            $"centre tables: {sizes}");

        Assert.Equal(BatchSize + 100, duplicates);
        Assert.Equal("committed=4007 compensated=1 rejected=4 parked/wait=2 parked/gap=1000", day3);
        Assert.Equal("dependency_missing,authority_expired", day3Waits);
        Assert.Equal("committed=5009 compensated=1 rejected=4 parked/wait=0 parked/gap=0", final);
        Assert.Equal(OfflineOps + MixedOps, site.Count);
        Assert.Equal(site, centre);
        Assert.Equal(1667, timeRows);
        Assert.Equal(1667 + 3, commitmentRows);
        Assert.Equal(1666, transferRows);
        Assert.Equal(2, receipts);
        Assert.Equal("2026-11", payments);
        Assert.Equal(5010, effects); // committed + compensated, one ledger row each
        Assert.Equal(siteSum, centreSum);
        Assert.Equal((1667 * 2.5m) + 30m, centreSum);
        Assert.Equal(0m, steel);
        Assert.Equal(steel, steelMoves);
        Assert.Equal(steel, siteSteel);
        Assert.Equal(0, outOfOrder);
        Assert.Equal(pending, applied);
        Assert.Equal(0, appliedAgain);
        Assert.Equal(0, mismatches);
        Assert.Equal(150, await CentreScalarAsync<long>(w, "SELECT count(*) FROM time_entry WHERE site_id = 'site-b'"));
        Assert.Equal(0, w.Centre.Retries);
    }

    [Fact]
    public async Task O2_thirty_sites_apply_at_once_the_limit_holds_and_the_cost_of_the_locked_row_and_of_committed_seq_is_measured()
    {
        const int sites = 30;
        const int perSite = 20;
        var sharedCounter = await RunThirtySitesAsync(sites, perSite, sharedLine: true, limit: 1_000_000m, gapless: true);
        var ownCounter = await RunThirtySitesAsync(sites, perSite, sharedLine: false, limit: 1_000_000m, gapless: true);
        var sharedSequence = await RunThirtySitesAsync(sites, perSite, sharedLine: true, limit: 1_000_000m, gapless: false);
        var ownSequence = await RunThirtySitesAsync(sites, perSite, sharedLine: false, limit: 1_000_000m, gapless: false);
        var tight = await RunThirtySitesAsync(sites, perSite, sharedLine: true, limit: 1000m, gapless: true);

        Log("O2 30 sites, all accepted, committed_seq from a counter row", $"one shared budget line: {sharedCounter.Line}; 30 separate lines: {ownCounter.Line}");
        Log("O2 30 sites, all accepted, committed_seq from a sequence", $"one shared budget line: {sharedSequence.Line}; 30 separate lines: {ownSequence.Line}");
        Log("O2 30 sites, tight limit", $"limit 1000.00, 600 requests of 10.00: {tight.Line}, committed {tight.Committed} accepted {tight.Accepted} rejected {tight.Rejected}");

        Assert.All(new[] { sharedCounter, ownCounter, sharedSequence, ownSequence }, r => Assert.Equal(sites * perSite, r.Accepted));
        Assert.Equal(sites * perSite, sharedCounter.DistinctCommittedSeq);
        Assert.Equal(sites * perSite, sharedCounter.MaxCommittedSeq); // gapless: 1..600
        Assert.Equal(sites * perSite, ownCounter.DistinctCommittedSeq);
        Assert.Equal(sites * perSite, ownCounter.MaxCommittedSeq); // gapless with 30 lines too
        Assert.Equal(sites * perSite, sharedSequence.DistinctCommittedSeq);
        Assert.Equal(sites * perSite, ownSequence.DistinctCommittedSeq);
        Assert.Equal(0, sharedCounter.Retries + ownCounter.Retries + sharedSequence.Retries + ownSequence.Retries + tight.Retries);
        Assert.Equal(100, tight.Accepted);
        Assert.Equal(sites * perSite - 100, tight.Rejected);
        Assert.Equal(1000m, tight.Committed);
        Assert.Equal(tight.Committed, tight.CommitmentSum);
        Assert.Equal(100, tight.MaxCommittedSeq); // rejected operations never take a committed_seq
    }

    private sealed record ThirtySites(string Line, int Accepted, int Rejected, decimal Committed, decimal CommitmentSum, long Micros, long DistinctCommittedSeq, long MaxCommittedSeq, long Retries);

    private sealed record OfflineWorld(Guid Line, Guid TightLine, Guid SentDispatch, Guid UnsentDispatch)
    {
        public Guid WaitingReceipt { get; set; }
    }

    private async Task<ThirtySites> RunThirtySitesAsync(int sites, int perSite, bool sharedLine, decimal limit, bool gapless)
    {
        await using var w = await NewWorldAsync();
        w.Centre.GaplessCommittedSeq = gapless;
        await WarmUpPoolAsync(w, sites);
        var lines = Enumerable.Range(0, sharedLine ? 1 : sites).Select(_ => Guid.CreateVersion7()).ToArray();
        foreach (var l in lines)
        {
            await SeedBudgetAsync(w, l, limit);
        }

        var latencies = new ConcurrentBag<long>();
        var outcomes = new ConcurrentBag<string>();
        var clock = Stopwatch.StartNew();
        await Task.WhenAll(Enumerable.Range(0, sites).Select(async s =>
        {
            for (var k = 1; k <= perSite; k++)
            {
                var op = new SyncOperation(Guid.CreateVersion7(), $"site-{s:00}", k, "commitment.add", lines[sharedLine ? 0 : s], "{\"amount\": 10}", [],
                    "budget_available", SyncSpikeRegistry.Reject, SyncSpikeRegistry.CurrentSchemaVersion, T0);
                var sw = Stopwatch.StartNew();
                var r = await w.Centre.ReceiveAsync(op, T0, Ct);
                latencies.Add(SyncSpikeDriver.Micros(sw));
                outcomes.Add(r.Own.Outcome);
            }
        }));
        var micros = SyncSpikeDriver.Micros(clock);

        var committed = await CentreScalarAsync<decimal>(w, "SELECT sum(committed) FROM budget_line");
        var sum = await CentreScalarAsync<decimal>(w, "SELECT COALESCE(sum(amount), 0) FROM commitment");
        var distinct = await CentreScalarAsync<long>(w, "SELECT count(DISTINCT committed_seq) FROM inbox");
        var max = await CentreScalarAsync<long>(w, "SELECT COALESCE(max(committed_seq), 0) FROM inbox");
        var all = latencies.ToList();
        var total = sites * perSite;
        var text = $"{total} ops from {sites} sites in {SyncSpikeDriver.Ms(micros)} ms = {SyncSpikeDriver.Rate(total, micros)} ops/s, p50 {SyncSpikeDriver.Ms(SyncSpikeDriver.Percentile(all, 50))} ms, " +
                   $"p95 {SyncSpikeDriver.Ms(SyncSpikeDriver.Percentile(all, 95))} ms, max {SyncSpikeDriver.Ms(all.Max())} ms, longest single-operation transaction {SyncSpikeDriver.Ms(w.Centre.MaxStepMicros)} ms, retries {w.Centre.Retries}";
        return new ThirtySites(text, outcomes.Count(o => o == CentreResult.Committed), outcomes.Count(o => o == CentreResult.Rejected), committed, sum, micros, distinct, max, w.Centre.Retries);
    }

    /// <summary>Opens the pool's connections before the clock starts, so a measurement is not mostly TCP and authentication setup.</summary>
    private static async Task WarmUpPoolAsync(SyncWorld w, int connections)
    {
        var open = new List<Npgsql.NpgsqlConnection>();
        for (var i = 0; i < connections; i++)
        {
            open.Add(await w.CentreSource.OpenConnectionAsync(Ct));
        }

        foreach (var c in open)
        {
            await c.DisposeAsync();
        }
    }

    /// <summary>
    /// Centre master data and site B's three online days. B syncs daily; its first dispatch goes out on day 0, its second is recorded on day 2
    /// after its last sync and only reaches the centre after A is back (so A's receipt for it must park, and must not stall A).
    /// </summary>
    private static async Task<OfflineWorld> SeedOfflineWorldAsync(SyncWorld w)
    {
        var line = Guid.CreateVersion7();
        var tight = Guid.CreateVersion7();
        await SeedBudgetAsync(w, line, 100000m);
        await SeedBudgetAsync(w, tight, 30m);
        await SeedStockAsync(w, "steel", 5m);
        await w.A.SetLocalStockAsync("steel", 6m, Ct); // A's stale view is one more than the centre holds
        await SeedPeriodAsync(w, "2026-10", closed: true);
        await SeedPeriodAsync(w, "2026-11", closed: false);
        await w.Centre.ExecAsync("INSERT INTO authority VALUES ('site-a', 10000, @e)", Ct, ("e", T0.AddDays(1)));
        var sent = Guid.Empty;
        for (var day = 0; day < 3; day++)
        {
            for (var k = 0; k < 50; k++)
            {
                await w.B.RecordAsync("time.entry", Guid.CreateVersion7(), new { hours = 8m }, T0.AddDays(day).AddMinutes(k), Ct);
            }

            if (day == 0)
            {
                sent = (await w.B.RecordAsync("transfer.dispatch", Guid.CreateVersion7(), new { item = "pipe", qty = 4m }, T0.AddHours(2), Ct)).OperationId;
            }

            await SyncSpikeDriver.PushAsync(w.B, w.Centre, T0.AddDays(day), Ct);
        }

        var unsent = (await w.B.RecordAsync("transfer.dispatch", Guid.CreateVersion7(), new { item = "pipe", qty = 6m }, T0.AddDays(2).AddHours(20), Ct)).OperationId;
        return new OfflineWorld(line, tight, sent, unsent);
    }

    /// <summary>
    /// 5,000 accept-class operations (time, commitment on a large line, dispatch) with 14 others woven in: 6 commitments against a 30.00 line
    /// (3 fit), 3 steel issues of 2 against a centre balance of 5 (the third is short), 2 receipts of B's dispatches (one already at the centre,
    /// one not), 2 payments (closed and open period), and an approval after the authority expired that holds the last 1,000 operations.
    /// </summary>
    private static async Task<List<SyncOperation>> RecordOfflineOpsAsync(SyncWorld w, OfflineWorld world)
    {
        var ops = new List<SyncOperation>(OfflineOps + MixedOps);
        var step = TimeSpan.FromDays(3) / OfflineOps;
        for (var i = 0; i < OfflineOps; i++)
        {
            var at = T0 + (step * i);
            if (await MixedAtAsync(w, world, i, at) is { } mixed)
            {
                ops.Add(mixed);
            }

            ops.Add((i % 3) switch
            {
                0 => await w.A.RecordAsync("time.entry", Guid.CreateVersion7(), new { hours = 1.5m }, at, Ct),
                1 => await w.A.RecordAsync("commitment.add", world.Line, new { amount = 2.5m }, at, Ct),
                _ => await w.A.RecordAsync("transfer.dispatch", Guid.CreateVersion7(), new { item = "pipe", qty = 1m }, at, Ct),
            });
        }

        return ops;
    }

    private static async Task<SyncOperation?> MixedAtAsync(SyncWorld w, OfflineWorld world, int i, DateTimeOffset at)
    {
        switch (i)
        {
            case 500 or 900 or 1300 or 1700 or 2100 or 2500:
                return await w.A.RecordAsync("commitment.add", world.TightLine, new { amount = 10m }, at, Ct);
            case 1000 or 2000 or 3000:
                return await w.A.RecordAsync("stock.issue", Guid.CreateVersion7(), new { item = "steel", qty = 2m }, at, Ct);
            case 1500:
                return await w.A.RecordAsync("transfer.receive", Guid.CreateVersion7(), new { item = "pipe", qty = 4m }, at, Ct, [world.SentDispatch]);
            case 3500:
                var receipt = await w.A.RecordAsync("transfer.receive", Guid.CreateVersion7(), new { item = "pipe", qty = 6m }, at, Ct, [world.UnsentDispatch]);
                world.WaitingReceipt = receipt.OperationId;
                return receipt;
            case 3800:
                return await w.A.RecordAsync("bank.payment", Guid.CreateVersion7(), new { period = "2026-10", amount = 900m }, at, Ct);
            case 3900:
                return await w.A.RecordAsync("bank.payment", Guid.CreateVersion7(), new { period = "2026-11", amount = 400m }, at, Ct);
            case 4000:
                return await w.A.RecordAsync("approval.apply", Guid.CreateVersion7(), new { amount = 2000m }, at, Ct);
            default:
                return null;
        }
    }

    private static Task<string> OutcomeCountsAsync(SyncWorld w) =>
        CentreScalarAsync<string>(w,
            "SELECT format('committed=%s compensated=%s rejected=%s parked/wait=%s parked/gap=%s', count(*) FILTER (WHERE outcome = 'committed'), count(*) FILTER (WHERE outcome = 'compensated'), " +
            "count(*) FILTER (WHERE outcome = 'rejected'), count(*) FILTER (WHERE parked_kind = 'wait'), count(*) FILTER (WHERE parked_kind = 'gap')) FROM inbox WHERE site_id = 'site-a'");

    /// <summary>Documents whose state at the site differs from the centre's verdict on the same operation_id (compared in C#; they are two servers).</summary>
    private static async Task<int> SiteCentreMismatchesAsync(SyncWorld w)
    {
        var centre = new Dictionary<Guid, string>();
        await using (var cmd = w.CentreSource.CreateCommand("SELECT operation_id, outcome FROM inbox WHERE site_id = 'site-a'"))
        await using (var r = await cmd.ExecuteReaderAsync(Ct))
        {
            while (await r.ReadAsync(Ct))
            {
                centre[r.GetGuid(0)] = r.GetString(1);
            }
        }

        var mismatches = 0;
        var seen = 0;
        await using (var cmd = w.A.Db.CreateCommand("SELECT operation_id, state FROM local_doc"))
        await using (var r = await cmd.ExecuteReaderAsync(Ct))
        {
            while (await r.ReadAsync(Ct))
            {
                seen++;
                mismatches += centre.TryGetValue(r.GetGuid(0), out var outcome) && outcome == r.GetString(1) ? 0 : 1;
            }
        }

        return mismatches + Math.Abs(centre.Count - seen);
    }

    /// <summary>Deterministic hostile delivery: batches of 500 shuffled with a fixed seed; the first batch is sent twice (lost acks) and 100 of the fifth again.</summary>
    private static List<SyncOperation> Deliver(List<SyncOperation> ops)
    {
        var rng = new Random(20261125);
        var messages = new List<SyncOperation>();
        for (var from = 0; from < ops.Count; from += BatchSize)
        {
            var batch = ops.Skip(from).Take(BatchSize).OrderBy(_ => rng.Next()).ToList();
            messages.AddRange(batch);
            if (from == 0)
            {
                messages.AddRange(batch.OrderBy(_ => rng.Next()));
            }

            if (from == 4 * BatchSize)
            {
                messages.AddRange(batch.Take(100));
            }
        }

        return messages;
    }
}
