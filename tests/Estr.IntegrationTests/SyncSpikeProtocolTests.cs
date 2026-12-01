using Npgsql;

namespace Estr.IntegrationTests;

/// <summary>
/// Phase 0 spike P0-7 «المزامنة»: two sites and a centre on three real PostgreSQL servers. Each test asserts the measured outcome
/// of one scenario and logs one line. Results are recorded in docs/adr/ADR-038-sync-spike.md. No test waits for a fixed time or races: every
/// interleaving is a message order the test chooses or a lock it holds while it polls pg_stat_activity, and the concurrent tests assert
/// invariants that hold in every order.
/// </summary>
[Collection(SyncSpikeSharedCluster.Name)]
public sealed class SyncSpikeProtocolTests(SyncSpikeCluster cluster, ITestOutputHelper output) : SyncSpikeTestBase(cluster, output)
{
    [Fact]
    public async Task S1_reversible_stock_issue_is_accepted_locally_then_compensated_and_the_site_reconciles_its_stock()
    {
        await using var w = await NewWorldAsync();
        await SeedStockAsync(w, "cement", 10m);
        await w.A.SetLocalStockAsync("cement", 10m, Ct);
        await w.B.SetLocalStockAsync("cement", 10m, Ct);
        var opA = await w.A.RecordAsync("stock.issue", Guid.CreateVersion7(), new { item = "cement", qty = 8m }, T0, Ct);
        var opB = await w.B.RecordAsync("stock.issue", Guid.CreateVersion7(), new { item = "cement", qty = 8m }, T0, Ct);

        Assert.Equal("tentative", (await w.A.DocAsync(opA.OperationId, Ct)).State);
        Assert.Equal(2m, await w.A.LocalStockAsync("cement", Ct)); // both sites issued from their own stale view of 10
        Assert.Equal(2m, await w.B.LocalStockAsync("cement", Ct));

        await SyncSpikeDriver.PushAsync(w.A, w.Centre, T0, Ct);
        await SyncSpikeDriver.PushAsync(w.B, w.Centre, T0, Ct);
        var laterB = await w.B.RecordAsync("stock.issue", Guid.CreateVersion7(), new { item = "cement", qty = 1m }, T0.AddHours(1), Ct); // still in flight
        await SyncSpikeDriver.PullAsync(w.A, w.Centre, Ct);
        await SyncSpikeDriver.PullAsync(w.B, w.Centre, Ct);
        var bAfterFirst = await w.B.LocalStockAsync("cement", Ct);

        await SyncSpikeDriver.PushAsync(w.B, w.Centre, T0.AddHours(1), Ct);
        await SyncSpikeDriver.PullAsync(w.B, w.Centre, Ct);
        var bAfterSecond = await w.B.LocalStockAsync("cement", Ct);

        var a = await w.A.DocAsync(opA.OperationId, Ct);
        var b = await w.B.DocAsync(opB.OperationId, Ct);
        var balance = await CentreScalarAsync<decimal>(w, "SELECT qty FROM stock_balance WHERE item = 'cement'");
        var moves = await CentreScalarAsync<decimal>(w, "SELECT sum(qty) FROM stock_move WHERE item = 'cement'");
        var adjustments = await CentreScalarAsync<decimal>(w, "SELECT COALESCE(sum(qty), 0) FROM stock_move WHERE kind = 'adjustment'");
        var exceptions = await CentreScalarAsync<long>(w, "SELECT count(*) FROM exception_item WHERE owner_role = 'storekeeper'");
        var corrections = await SiteScalarAsync<long>(w.B, "SELECT count(*) FROM local_correction");
        Log("S1 compensate", $"site A {a.State} local {await w.A.LocalStockAsync("cement", Ct)}, site B {b.State} link={b.Link}; centre balance {balance}, sum of moves {moves}, correction entries {adjustments}, " +
            $"exception items {exceptions}; site B local stock after compensation verdict {bAfterFirst} (centre 0 less its own 1 still in flight), after that one was compensated too {bAfterSecond}, local corrections {corrections}");

        Assert.Equal("committed", a.State);
        Assert.Equal("compensated", b.State);
        Assert.Equal("compensated", (await w.B.DocAsync(laterB.OperationId, Ct)).State);
        Assert.StartsWith("exception/", b.Link, StringComparison.Ordinal);
        Assert.Equal(0m, balance);
        Assert.Equal(balance, moves); // the balance is exactly the sum of the append-only moves
        Assert.Equal(7m, adjustments);
        Assert.Equal(2, exceptions);
        Assert.Equal(-1m, bAfterFirst);
        Assert.Equal(0m, bAfterSecond);
        Assert.Equal(balance, bAfterSecond);
        Assert.Equal(2, corrections);
        Assert.Equal(2m, await w.A.LocalStockAsync("cement", Ct)); // a committed verdict carries no balance: A's cache stays stale (ADR, not tested: master-data feed)
    }

    [Fact]
    public async Task S2_irreversible_payment_in_a_closed_period_is_rejected_with_a_reason_and_leaves_no_trace()
    {
        await using var w = await NewWorldAsync();
        await SeedPeriodAsync(w, "2026-09", closed: true);
        await SeedPeriodAsync(w, "2026-11", closed: false);
        var refused = await w.A.RecordAsync("bank.payment", Guid.CreateVersion7(), new { period = "2026-09", amount = 5000m }, T0, Ct);
        var allowed = await w.A.RecordAsync("bank.payment", Guid.CreateVersion7(), new { period = "2026-11", amount = 700m }, T0, Ct);
        Assert.Equal("tentative", (await w.A.DocAsync(refused.OperationId, Ct)).State); // never final on the site

        await SyncSpikeDriver.PushAsync(w.A, w.Centre, T0, Ct);
        await SyncSpikeDriver.PullAsync(w.A, w.Centre, Ct);

        var doc = await w.A.DocAsync(refused.OperationId, Ct);
        var ok = await w.A.DocAsync(allowed.OperationId, Ct);
        var payments = await CentreScalarAsync<long>(w, "SELECT count(*) FROM payment");
        var inClosed = await CentreScalarAsync<long>(w, "SELECT count(*) FROM payment WHERE period = '2026-09'");
        Log("S2 rejected-with-reason", $"closed period: {doc.State} reason='{doc.Reason}'; open period: {ok.State}; payment rows {payments} (in closed period {inClosed})");

        Assert.Equal("rejected", doc.State);
        Assert.False(string.IsNullOrWhiteSpace(doc.Reason)); // a rejection without a written reason is forbidden (also a CHECK on every table)
        Assert.Contains("الفترة المالية مقفلة", doc.Reason, StringComparison.Ordinal);
        Assert.Equal("committed", ok.State);
        Assert.Equal(1, payments);
        Assert.Equal(0, inClosed);
    }

    [Fact]
    public async Task S3_a_receipt_parks_until_the_other_sites_dispatch_arrives_then_is_released_in_order()
    {
        await using var w = await NewWorldAsync();
        var dispatch = await w.A.RecordAsync("transfer.dispatch", Guid.CreateVersion7(), new { item = "rebar", qty = 40m }, T0, Ct);
        var receive = await w.B.RecordAsync("transfer.receive", Guid.CreateVersion7(), new { item = "rebar", qty = 40m }, T0.AddHours(1), Ct, [dispatch.OperationId]);

        var first = await SyncSpikeDriver.PushAsync(w.B, w.Centre, T0.AddHours(2), Ct);
        var parked = first.Single().Own;
        var receiptsBefore = await CentreScalarAsync<long>(w, "SELECT count(*) FROM transfer_receipt");
        Assert.Equal(CentreResult.Parked, parked.Outcome);
        Assert.Equal("dependency_missing", parked.ReasonCode);
        Assert.Equal(0, receiptsBefore);

        var second = await SyncSpikeDriver.PushAsync(w.A, w.Centre, T0.AddHours(3), Ct);
        var released = second.Single().Results.Single(r => r.OperationId == receive.OperationId);
        await SyncSpikeDriver.PullAsync(w.B, w.Centre, Ct);
        var dispatchSeq = await CentreScalarAsync<long>(w, "SELECT committed_seq FROM inbox WHERE operation_id = @o", ("o", dispatch.OperationId));
        var receiptSeq = await CentreScalarAsync<long>(w, "SELECT committed_seq FROM inbox WHERE operation_id = @o", ("o", receive.OperationId));
        var doc = await w.B.DocAsync(receive.OperationId, Ct);
        Log("S3 parked dependency", $"B receipt first {parked.Outcome}/{parked.ReasonCode}; after A dispatch: {released.Outcome}, committed_seq dispatch={dispatchSeq} < receipt={receiptSeq}, B document {doc.State}");

        Assert.Equal(CentreResult.Committed, released.Outcome);
        Assert.True(dispatchSeq < receiptSeq);
        Assert.Equal("committed", doc.State);
        Assert.Equal(1, await CentreScalarAsync<long>(w, "SELECT count(*) FROM transfer_receipt"));
    }

    [Fact]
    public async Task S3b_a_dependency_that_never_arrives_raises_an_exception_with_an_owner_and_loses_nothing()
    {
        await using var w = await NewWorldAsync();
        var missingDispatch = Guid.CreateVersion7();
        var receive = await w.B.RecordAsync("transfer.receive", Guid.CreateVersion7(), new { item = "sand", qty = 5m }, T0, Ct, [missingDispatch]);
        await SyncSpikeDriver.PushAsync(w.B, w.Centre, T0, Ct);

        var early = await w.Centre.ExpireParkedAsync(T0.AddMinutes(29), TimeSpan.FromMinutes(30), Ct);
        var late = await w.Centre.ExpireParkedAsync(T0.AddMinutes(31), TimeSpan.FromMinutes(30), Ct);
        var again = await w.Centre.ExpireParkedAsync(T0.AddHours(5), TimeSpan.FromMinutes(30), Ct); // raising twice would duplicate the work item
        var owner = await CentreScalarAsync<string>(w, "SELECT owner_role FROM exception_item WHERE operation_id = @o", ("o", receive.OperationId));
        var stillParked = await w.Centre.QueryOutcomeAsync(receive.OperationId, Ct);
        Log("S3b parked timeout", $"before ttl {early.Count} exceptions, after ttl {late.Count} (owner {owner}), repeated run {again.Count}, operation still {stillParked!.Outcome}");

        Assert.Empty(early);
        Assert.Single(late);
        Assert.Empty(again);
        Assert.Equal("data_steward", owner);
        Assert.Equal(CentreResult.Parked, stillParked.Outcome);
    }

    [Fact]
    public async Task S4_duplicate_delivery_has_one_effect_and_a_changed_body_under_the_same_key_is_refused_stored_and_sent_back()
    {
        await using var w = await NewWorldAsync();
        var line = Guid.CreateVersion7();
        await SeedBudgetAsync(w, line, 100m);
        var op = await w.A.RecordAsync("commitment.add", line, new { amount = 10m }, T0, Ct);

        var deliveries = new List<ReceiveOutcome>();
        for (var i = 0; i < 3; i++)
        {
            deliveries.Add(await w.Centre.ReceiveAsync(op, T0, Ct));
        }

        var tampered = op with { PayloadJson = "{\"amount\": 99}" };
        var refused = await w.Centre.ReceiveAsync(tampered, T0, Ct);
        var refusedAgain = await w.Centre.ReceiveAsync(tampered, T0, Ct);
        var concurrent = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => w.Centre.ReceiveAsync(op, T0, Ct)));
        var effects = await CentreScalarAsync<long>(w, "SELECT count(*) FROM commitment");
        var committed = await CentreScalarAsync<decimal>(w, "SELECT committed FROM budget_line");
        var inbox = await CentreScalarAsync<long>(w, "SELECT count(*) FROM inbox");
        var refusals = await CentreScalarAsync<long>(w, "SELECT count(*) FROM rejection_log WHERE reason_code = 'idempotency_key_reused'");
        var messages = await CentreScalarAsync<long>(w, "SELECT count(*) FROM outbound_result");
        Log("S4 idempotent", $"3 deliveries -> duplicate flags [{string.Join(',', deliveries.Select(d => d.Duplicate))}], +8 concurrent replays all duplicates={concurrent.All(c => c.Duplicate)}, " +
            $"tampered body {refused.Own.Outcome}/{refused.Own.ReasonCode} scope {refused.Own.Scope} (sent again: duplicate={refusedAgain.Duplicate}), commitment rows {effects}, committed {committed}, inbox rows {inbox}, " +
            $"stored refusals {refusals}, verdict messages {messages} (1 committed + 1 refusal)");

        Assert.Equal([false, true, true], deliveries.Select(d => d.Duplicate));
        Assert.All(deliveries, d => Assert.Equal(CentreResult.Committed, d.Own.Outcome));
        Assert.All(concurrent, c => Assert.True(c.Duplicate));
        Assert.Equal(CentreResult.Rejected, refused.Own.Outcome);
        Assert.Equal("idempotency_key_reused", refused.Own.ReasonCode);
        Assert.Equal(CentreResult.DeliveryScope, refused.Own.Scope);
        Assert.False(refused.Stored);
        Assert.True(refusedAgain.Duplicate);
        Assert.Equal(refused.Own.MessageId, refusedAgain.Own.MessageId);
        Assert.Equal(1, effects);
        Assert.Equal(10m, committed);
        Assert.Equal(1, inbox);
        Assert.Equal(1, refusals);
        Assert.Equal(2, messages);
    }

    [Fact]
    public async Task S5_out_of_order_delivery_is_resequenced_per_site_by_seq()
    {
        await using var w = await NewWorldAsync();
        var ops = new List<SyncOperation>();
        for (var i = 1; i <= 6; i++)
        {
            ops.Add(await w.A.RecordAsync("time.entry", Guid.CreateVersion7(), new { hours = (decimal)i }, T0.AddMinutes(10 - i), Ct)); // wall clock runs backwards on purpose
        }

        var order = new[] { 4, 2, 3, 6, 1, 5 };
        var outcomes = new List<ReceiveOutcome>();
        foreach (var seq in order)
        {
            outcomes.Add(await w.Centre.ReceiveAsync(ops[seq - 1], T0, Ct));
        }

        var committedSeqs = new List<long>();
        foreach (var o in ops)
        {
            committedSeqs.Add(await CentreScalarAsync<long>(w, "SELECT committed_seq FROM inbox WHERE operation_id = @o", ("o", o.OperationId)));
        }

        var parkedWhileWaiting = outcomes.Take(4).Count(o => o.Own.Outcome == CentreResult.Parked);
        var releasedByFirst = outcomes[4].Results.Count(r => r.Outcome == CentreResult.Committed);
        Log("S5 out-of-order", $"delivery order [{string.Join(',', order)}], parked while a predecessor was missing {parkedWhileWaiting}, seq 1 released {releasedByFirst} (one transaction each), committed_seq by seq [{string.Join(',', committedSeqs)}], max resequencer queue {w.Centre.MaxGapQueue}");

        Assert.Equal(4, parkedWhileWaiting);
        Assert.Equal(4, releasedByFirst); // 1, 2, 3, 4 (6 still waits for 5)
        Assert.Equal([1L, 2, 3, 4, 5, 6], committedSeqs);
        Assert.Equal(4, w.Centre.MaxGapQueue);
        Assert.Equal(6, await CentreScalarAsync<long>(w, "SELECT count(*) FROM time_entry"));
    }

    [Fact]
    public async Task S6_clock_skew_between_sites_does_not_change_the_order_seq_and_arrival_decide()
    {
        await using var w = await NewWorldAsync();
        var a1 = await w.A.RecordAsync("time.entry", Guid.CreateVersion7(), new { hours = 1m }, T0.AddHours(6), Ct); // site A clock is 6 h fast
        var a2 = await w.A.RecordAsync("time.entry", Guid.CreateVersion7(), new { hours = 2m }, T0.AddHours(5), Ct); // and its second op is "earlier"
        var b1 = await w.B.RecordAsync("time.entry", Guid.CreateVersion7(), new { hours = 3m }, T0.AddHours(-6), Ct); // site B is 6 h slow
        await SyncSpikeDriver.PushAsync(w.B, w.Centre, T0, Ct);
        await SyncSpikeDriver.PushAsync(w.A, w.Centre, T0, Ct);

        var order = await w.Centre.ScalarAsync<string>(
            "SELECT string_agg(operation_id::text, ',' ORDER BY committed_seq) FROM inbox", Ct);
        var expected = string.Join(',', b1.OperationId, a1.OperationId, a2.OperationId);
        Log("S6 clock skew +/-6h", $"centre commit order = arrival then seq (B first, then A seq 1, A seq 2) despite created_at A1={a1.CreatedAt:HH:mm} A2={a2.CreatedAt:HH:mm} B1={b1.CreatedAt:HH:mm}; order matches={order == expected}");

        Assert.Equal(expected, order);
    }

    [Fact]
    public async Task S7_approval_inside_a_signed_authority_is_ratified_expired_authority_parks_and_holds_the_site_above_limit_rejects()
    {
        await using var w = await NewWorldAsync();
        await w.Centre.ExecAsync("INSERT INTO authority VALUES ('site-a', 10000, @e)", Ct, ("e", T0.AddDays(1)));
        var inside = await w.A.RecordAsync("approval.apply", Guid.CreateVersion7(), new { amount = 3000m }, T0, Ct);
        var offlineInside = await w.A.RecordAsync("approval.apply", Guid.CreateVersion7(), new { amount = 5000m }, T0.AddDays(2), Ct);
        var offlineAbove = await w.A.RecordAsync("approval.apply", Guid.CreateVersion7(), new { amount = 20000m }, T0.AddDays(2), Ct);

        // the first reaches the centre while the authority is valid; the other two return after it expired (site offline for two days)
        var sync1 = await w.Centre.ReceiveAsync(inside, T0, Ct);
        var sync2 = await w.Centre.ReceiveAsync(offlineInside, T0.AddDays(2), Ct);
        var sync3 = await w.Centre.ReceiveAsync(offlineAbove, T0.AddDays(2), Ct);
        await w.Centre.ExecAsync("UPDATE authority SET expires_at = @e WHERE site_id = 'site-a'", Ct, ("e", T0.AddDays(30))); // the centre renews it
        var released = await w.Centre.ReevaluateParkedAsync(T0.AddDays(2), Ct);
        Log("S7 authority", $"valid: {sync1.Own.Outcome}; expired offline: {sync2.Own.Outcome}/{sync2.Own.ReasonCode}, the next one held behind it {sync3.Own.Outcome}/{sync3.Own.ReasonCode}; after renewal: " +
            string.Join(", ", released.Select(r => $"{r.Outcome}/{r.ReasonCode}")));

        Assert.Equal(CentreResult.Committed, sync1.Own.Outcome);
        Assert.Equal(CentreResult.Parked, sync2.Own.Outcome);
        Assert.Equal("authority_expired", sync2.Own.ReasonCode);
        Assert.Equal(CentreResult.Parked, sync3.Own.Outcome);
        Assert.Equal("gap", sync3.Own.ReasonCode); // approval.apply holds_site_order: the later seq waits behind it
        Assert.Collection(released, r => Assert.Equal(CentreResult.Committed, r.Outcome), r => Assert.Equal("above_authority_limit", r.ReasonCode));
        Assert.Equal(2, await CentreScalarAsync<long>(w, "SELECT count(*) FROM approval"));
    }

    [Fact]
    public async Task S8_two_sites_writing_one_record_the_second_is_refused_as_an_ownership_violation()
    {
        await using var w = await NewWorldAsync();
        var record = Guid.CreateVersion7();
        await w.Centre.ExecAsync("INSERT INTO record_owner (record_id, owner_site, body) VALUES (@r, 'site-a', 'v1')", Ct, ("r", record));
        var byOwner = await w.A.RecordAsync("doc.edit", record, new { body = "edited by A" }, T0, Ct);
        var byOther = await w.B.RecordAsync("doc.edit", record, new { body = "edited by B" }, T0.AddMinutes(5), Ct);
        await SyncSpikeDriver.PushAsync(w.B, w.Centre, T0, Ct);
        await SyncSpikeDriver.PushAsync(w.A, w.Centre, T0, Ct);
        await SyncSpikeDriver.PullAsync(w.B, w.Centre, Ct);

        var body = await CentreScalarAsync<string>(w, "SELECT body FROM record_owner WHERE record_id = @r", ("r", record));
        var version = await CentreScalarAsync<int>(w, "SELECT version FROM record_owner WHERE record_id = @r", ("r", record));
        var docB = await w.B.DocAsync(byOther.OperationId, Ct);
        Log("S8 single owner", $"B (arrived first, later wall clock) {docB.State}; A (owner) {(await w.Centre.QueryOutcomeAsync(byOwner.OperationId, Ct))!.Outcome}; record body='{body}' version {version}");

        Assert.Equal("rejected", docB.State);
        Assert.Contains("يملكه موقع آخر", docB.Reason, StringComparison.Ordinal);
        Assert.Equal("edited by A", body);
        Assert.Equal(2, version);
    }

    [Fact]
    public async Task S9_schema_versions_n_n1_n2_are_accepted_older_is_refused_newer_waits_and_holds_the_site_until_the_centre_upgrade()
    {
        await using var w = await NewWorldAsync();
        var ops = new List<SyncOperation>();
        foreach (var version in new[] { 3, 2, 1, 0, 4, 3 })
        {
            ops.Add(await w.A.RecordAsync("time.entry", Guid.CreateVersion7(), new { hours = 1m }, T0, Ct, schemaVersion: version));
        }

        var outcomes = (await SyncSpikeDriver.PushAsync(w.A, w.Centre, T0, Ct)).Select(o => o.Own).ToList();
        var upgraded = new SyncCentre(w.CentreSource) { SchemaVersion = 4 };
        var after = await upgraded.ReevaluateParkedAsync(T0, Ct);
        var v4Seq = await CentreScalarAsync<long>(w, "SELECT committed_seq FROM inbox WHERE operation_id = @o", ("o", ops[4].OperationId));
        var lastSeq = await CentreScalarAsync<long>(w, "SELECT committed_seq FROM inbox WHERE operation_id = @o", ("o", ops[5].OperationId));
        Log("S9 schema_version", $"centre N=3: v3 {outcomes[0].Outcome}, v2 {outcomes[1].Outcome}, v1 {outcomes[2].Outcome}, v0 {outcomes[3].Outcome}/{outcomes[3].ReasonCode}, v4 {outcomes[4].Outcome}/{outcomes[4].ReasonCode}, " +
            $"next v3 held behind it {outcomes[5].Outcome}/{outcomes[5].ReasonCode}; after centre upgrade to 4: {string.Join(", ", after.Select(a => a.Outcome))}, committed_seq v4={v4Seq} < next={lastSeq}");

        Assert.All(outcomes.Take(3), o => Assert.Equal(CentreResult.Committed, o.Outcome));
        Assert.Equal("schema_unsupported", outcomes[3].ReasonCode);
        Assert.Equal("awaiting_upgrade", outcomes[4].ReasonCode);
        Assert.Equal("gap", outcomes[5].ReasonCode);
        Assert.Equal([CentreResult.Committed, CentreResult.Committed], after.Select(a => a.Outcome));
        Assert.True(v4Seq < lastSeq);
    }

    [Fact]
    public async Task S10_uncertain_outcome_the_site_asks_the_centre_before_it_resends_and_a_redelivered_verdict_changes_nothing()
    {
        await using var w = await NewWorldAsync();
        var line = Guid.CreateVersion7();
        await SeedBudgetAsync(w, line, 100m);
        var reached = await w.A.RecordAsync("commitment.add", line, new { amount = 25m }, T0, Ct);
        var lost = await w.A.RecordAsync("commitment.add", line, new { amount = 30m }, T0, Ct);

        await w.Centre.ReceiveAsync(reached, T0, Ct); // the centre applied it, then the connection was cut: the site never saw the ack
        var known = await w.Centre.QueryOutcomeAsync(reached.OperationId, Ct);
        var unknown = await w.Centre.QueryOutcomeAsync(lost.OperationId, Ct);
        foreach (var op in await w.A.PendingAsync(10, Ct))
        {
            if (await w.Centre.QueryOutcomeAsync(op.OperationId, Ct) is null)
            {
                await w.Centre.ReceiveAsync(op, T0, Ct); // only what the centre does not know is sent again
            }
        }

        var verdicts = await w.Centre.PullResultsAsync("site-a", Ct);
        await SyncSpikeDriver.PullAsync(w.A, w.Centre, Ct);
        var before = await SiteScalarAsync<string>(w.A, "SELECT string_agg(operation_id::text || '=' || state || '/' || COALESCE(link, ''), ',' ORDER BY operation_id) FROM local_doc");
        var reapplied = new List<bool>();
        foreach (var v in verdicts)
        {
            reapplied.Add(await w.A.ApplyResultAsync(v, Ct)); // the same message again, directly
            reapplied.Add(await w.A.ApplyResultAsync(v with { Outcome = CentreResult.Rejected, Reason = "forged" }, Ct)); // same message_id, other content
        }

        var docsAfter = await SiteScalarAsync<string>(w.A, "SELECT string_agg(operation_id::text || '=' || state || '/' || COALESCE(link, ''), ',' ORDER BY operation_id) FROM local_doc");
        var committed = await CentreScalarAsync<decimal>(w, "SELECT committed FROM budget_line");
        Log("S10 uncertain outcome", $"query-before-resend: reached op known={known?.Outcome}, lost op known={(unknown is null ? "no (resent)" : unknown.Outcome)}; committed {committed}; " +
            $"{verdicts.Count} verdicts re-delivered directly to the site twice each (once altered): applied [{string.Join(',', reapplied)}], documents unchanged={before == docsAfter}");

        Assert.Equal(CentreResult.Committed, known!.Outcome);
        Assert.Null(unknown);
        Assert.Equal(55m, committed);
        Assert.Equal(2, verdicts.Count);
        Assert.All(reapplied, Assert.False);
        Assert.Equal(before, docsAfter);
        Assert.Equal("committed", (await w.A.DocAsync(reached.OperationId, Ct)).State);
        Assert.Equal("committed", (await w.A.DocAsync(lost.OperationId, Ct)).State);
    }

    [Fact]
    public async Task S11_the_same_operation_id_from_two_sites_is_a_verdict_not_a_key_error_also_when_both_race()
    {
        await using var w = await NewWorldAsync();
        var original = await w.A.RecordAsync("time.entry", Guid.CreateVersion7(), new { hours = 2m }, T0, Ct);
        await w.Centre.ReceiveAsync(original, T0, Ct);
        var clash = new SyncOperation(original.OperationId, "site-b", 1, "time.entry", Guid.CreateVersion7(), "{\"hours\": 9}", [], "none", SyncSpikeRegistry.Accept, 3, T0);
        var sequential = await w.Centre.ReceiveAsync(clash, T0, Ct);

        // the race: a transaction of site A holds an uncommitted inbox row for id X; site B delivers X and waits on the unique key, then sees it
        var x = Guid.CreateVersion7();
        var hold = await HoldAsync(w,
            "INSERT INTO inbox (operation_id, site_id, seq, kind, record_id, payload, depends_on, dependency_check, merge_policy, schema_version, created_at, fingerprint, received_at, outcome, parked_kind) " +
            "VALUES (@x, 'site-a', 99, 'time.entry', @r, '{}', '{}', 'none', 'accept', 3, @t, 'in-flight', @t, 'parked', 'gap')", ("x", x), ("r", Guid.CreateVersion7()), ("t", T0));
        var racing = w.Centre.ReceiveAsync(clash with { OperationId = x, Seq = 2 }, T0, Ct);
        var waiting = await WaitForLockWaitersAsync(w, 1);
        await ReleaseAsync(hold);
        var raced = await racing;
        await SyncSpikeDriver.PullAsync(w.B, w.Centre, Ct);
        var refusalsB = await CentreScalarAsync<long>(w, "SELECT count(*) FROM rejection_log WHERE site_id = 'site-b' AND reason_code = 'operation_id_conflict'");
        Log("S11 operation_id from two sites", $"sequential: {sequential.Own.Outcome}/{sequential.Own.ReasonCode} stored={sequential.Stored}; racing ({waiting} backend waited on the unique key): " +
            $"{raced.Own.Outcome}/{raced.Own.ReasonCode} stored={raced.Stored}; A's operation still {(await w.Centre.QueryOutcomeAsync(original.OperationId, Ct))!.Outcome}; refusals stored for B {refusalsB}");

        Assert.Equal("operation_id_conflict", sequential.Own.ReasonCode);
        Assert.False(sequential.Stored);
        Assert.Equal(1, waiting);
        Assert.Equal("operation_id_conflict", raced.Own.ReasonCode);
        Assert.False(raced.Stored);
        Assert.Equal(2, refusalsB);
        Assert.Equal(1, await CentreScalarAsync<long>(w, "SELECT count(*) FROM time_entry"));
        Assert.Equal(CentreResult.Committed, (await w.Centre.QueryOutcomeAsync(original.OperationId, Ct))!.Outcome);
    }

    [Fact]
    public async Task S12_every_refusal_reaches_the_site_seq_reused_after_a_restore_from_backup_and_a_reused_key_end_to_end()
    {
        await using var w = await NewWorldAsync();
        for (var i = 1; i <= 3; i++)
        {
            await w.A.RecordAsync("time.entry", Guid.CreateVersion7(), new { hours = (decimal)i }, T0, Ct);
        }

        await SyncSpikeDriver.PushAsync(w.A, w.Centre, T0, Ct);
        await SyncSpikeDriver.PullAsync(w.A, w.Centre, Ct);

        // the site server is restored from a backup taken after seq 1: seq 2 and 3 are gone locally, the centre has them
        await SiteExecAsync(w.A, "DELETE FROM local_doc WHERE operation_id IN (SELECT operation_id FROM outbox WHERE seq > 1); DELETE FROM outbox WHERE seq > 1; UPDATE site_counter SET last_seq = 1");
        var reborn = await w.A.RecordAsync("time.entry", Guid.CreateVersion7(), new { hours = 7m }, T0.AddHours(1), Ct);
        var pushed = (await SyncSpikeDriver.PushAsync(w.A, w.Centre, T0.AddHours(1), Ct)).Single();
        var status = await SiteScalarAsync<string>(w.A, "SELECT status FROM outbox WHERE operation_id = @o", ("o", reborn.OperationId));
        await SyncSpikeDriver.PullAsync(w.A, w.Centre, Ct);
        var doc = await w.A.DocAsync(reborn.OperationId, Ct);
        var counter = await SiteScalarAsync<long>(w.A, "SELECT last_seq FROM site_counter");
        var fresh = await w.A.RecordAsync("time.entry", Guid.CreateVersion7(), new { hours = 7m }, T0.AddHours(2), Ct);
        var freshOutcome = (await SyncSpikeDriver.PushAsync(w.A, w.Centre, T0.AddHours(2), Ct)).Single();

        // a reused key: the site's outbox row is altered after it was committed and sent again
        var line = Guid.CreateVersion7();
        await SeedBudgetAsync(w, line, 100m);
        var commitment = await w.A.RecordAsync("commitment.add", line, new { amount = 10m }, T0, Ct);
        await SyncSpikeDriver.PushAsync(w.A, w.Centre, T0, Ct);
        await SyncSpikeDriver.PullAsync(w.A, w.Centre, Ct);
        await SiteExecAsync(w.A, "UPDATE outbox SET payload = '{\"amount\": 99}', status = 'pending' WHERE operation_id = @o", ("o", commitment.OperationId));
        var reused = (await SyncSpikeDriver.PushAsync(w.A, w.Centre, T0, Ct)).Single();
        await SyncSpikeDriver.PullAsync(w.A, w.Centre, Ct);
        var resentNothing = await SyncSpikeDriver.PushAsync(w.A, w.Centre, T0, Ct);
        var siteRefusals = await SiteScalarAsync<string>(w.A, "SELECT string_agg(reason_code, ',' ORDER BY reason_code) FROM site_rejection");
        var commitmentDoc = await w.A.DocAsync(commitment.OperationId, Ct);
        Log("S12 refusals reach the site", $"restored site re-used seq {reborn.Seq}: {pushed.Own.Outcome}/{pushed.Own.ReasonCode} link {pushed.Own.Link}, outbox {status}, document {doc.State}, counter moved to {counter}, " +
            $"next op seq {fresh.Seq} {freshOutcome.Own.Outcome}; altered body under a used key: {reused.Own.ReasonCode}, committed document stays {commitmentDoc.State}, centre committed " +
            $"{await CentreScalarAsync<decimal>(w, "SELECT committed FROM budget_line")}; site refusal log [{siteRefusals}]; resent after refusal {resentNothing.Count}");

        Assert.False(pushed.Stored);
        Assert.Equal("seq_reused", pushed.Own.ReasonCode);
        Assert.Equal("next_seq/4", pushed.Own.Link);
        Assert.Equal("refused", status);
        Assert.Equal("rejected", doc.State);
        Assert.Contains("رقم التسلسل", doc.Reason, StringComparison.Ordinal);
        Assert.Equal(3, counter);
        Assert.Equal(4, fresh.Seq);
        Assert.Equal(CentreResult.Committed, freshOutcome.Own.Outcome);
        Assert.Equal(4, await CentreScalarAsync<long>(w, "SELECT count(*) FROM time_entry"));
        Assert.Equal("idempotency_key_reused", reused.Own.ReasonCode);
        Assert.Equal("committed", commitmentDoc.State);
        Assert.Equal(10m, await CentreScalarAsync<decimal>(w, "SELECT committed FROM budget_line"));
        Assert.Equal("idempotency_key_reused,seq_reused", siteRefusals);
        Assert.Empty(resentNothing);
        Assert.Equal(2, await CentreScalarAsync<long>(w, "SELECT count(*) FROM rejection_log"));
    }

    [Fact]
    public async Task S13_a_parked_wait_holds_later_seqs_of_its_site_only_for_kinds_that_hold_site_order()
    {
        await using var w = await NewWorldAsync();
        await w.Centre.ExecAsync("INSERT INTO authority VALUES ('site-a', 10000, @e)", Ct, ("e", T0.AddHours(-1)));
        var approval = await w.A.RecordAsync("approval.apply", Guid.CreateVersion7(), new { amount = 100m }, T0, Ct);
        var t2 = await w.A.RecordAsync("time.entry", Guid.CreateVersion7(), new { hours = 1m }, T0, Ct);
        var t3 = await w.A.RecordAsync("time.entry", Guid.CreateVersion7(), new { hours = 2m }, T0, Ct);
        var receipt = await w.B.RecordAsync("transfer.receive", Guid.CreateVersion7(), new { item = "pipe", qty = 1m }, T0, Ct, [Guid.CreateVersion7()]);
        var bTime = await w.B.RecordAsync("time.entry", Guid.CreateVersion7(), new { hours = 3m }, T0, Ct);

        var a = (await SyncSpikeDriver.PushAsync(w.A, w.Centre, T0, Ct)).Select(o => o.Own).ToList();
        var b = (await SyncSpikeDriver.PushAsync(w.B, w.Centre, T0, Ct)).Select(o => o.Own).ToList();
        var heldTime = await CentreScalarAsync<long>(w, "SELECT count(*) FROM time_entry WHERE site_id = 'site-a'");
        await w.Centre.ExecAsync("UPDATE authority SET expires_at = @e WHERE site_id = 'site-a'", Ct, ("e", T0.AddDays(30)));
        var released = await w.Centre.ReevaluateParkedAsync(T0, Ct);
        var order = await CentreScalarAsync<string>(w, "SELECT string_agg(operation_id::text, ',' ORDER BY committed_seq) FROM inbox WHERE site_id = 'site-a'");
        Log("S13 holds_site_order", $"approval.apply (holds): {a[0].Outcome}/{a[0].ReasonCode}, then {a[1].Outcome}/{a[1].ReasonCode}, {a[2].Outcome}/{a[2].ReasonCode}, A time rows while held {heldTime}; " +
            $"after renewal released [{string.Join(",", released.Select(r => r.Outcome))}] in seq order={order == string.Join(',', approval.OperationId, t2.OperationId, t3.OperationId)}; " +
            $"transfer.receive (does not hold): {b[0].Outcome}/{b[0].ReasonCode}, B's next {b[1].Outcome}");

        Assert.True(SyncSpikeRegistry.Get("approval.apply").HoldsSiteOrder);
        Assert.False(SyncSpikeRegistry.Get("transfer.receive").HoldsSiteOrder);
        Assert.Equal("authority_expired", a[0].ReasonCode);
        Assert.Equal(["gap", "gap"], a.Skip(1).Select(o => o.ReasonCode));
        Assert.Equal(0, heldTime);
        Assert.Equal([CentreResult.Committed, CentreResult.Committed, CentreResult.Committed], released.Select(r => r.Outcome));
        Assert.Equal(string.Join(',', approval.OperationId, t2.OperationId, t3.OperationId), order);
        Assert.Equal("dependency_missing", b[0].ReasonCode);
        Assert.Equal(CentreResult.Committed, b[1].Outcome);
        Assert.Equal(CentreResult.Parked, (await w.Centre.QueryOutcomeAsync(receipt.OperationId, Ct))!.Outcome);
        Assert.Equal(CentreResult.Committed, (await w.Centre.QueryOutcomeAsync(bTime.OperationId, Ct))!.Outcome);
    }

    [Fact]
    public async Task S14_dependents_are_released_on_every_terminal_verdict_and_no_wake_up_is_lost_when_dependencies_commit_concurrently()
    {
        await using var w = await NewWorldAsync();

        // (a) a rejected dependency: a waiting receipt is decided at once, a later one is refused on arrival
        var badDispatch = await w.A.RecordAsync("transfer.dispatch", Guid.CreateVersion7(), new { item = "rebar", qty = 1m }, T0, Ct, schemaVersion: 0);
        var waitingReceipt = await w.B.RecordAsync("transfer.receive", Guid.CreateVersion7(), new { item = "rebar", qty = 1m }, T0, Ct, [badDispatch.OperationId]);
        await SyncSpikeDriver.PushAsync(w.B, w.Centre, T0, Ct);
        var onReject = (await SyncSpikeDriver.PushAsync(w.A, w.Centre, T0, Ct)).Single().Results;
        var lateReceipt = await w.B.RecordAsync("transfer.receive", Guid.CreateVersion7(), new { item = "rebar", qty = 1m }, T0, Ct, [badDispatch.OperationId]);
        var late = (await SyncSpikeDriver.PushAsync(w.B, w.Centre, T0, Ct)).Single().Own;
        await SyncSpikeDriver.PullAsync(w.B, w.Centre, Ct);
        var released = onReject.Single(r => r.OperationId == waitingReceipt.OperationId);

        // (b) two dependencies from two sites commit at the same time while the receipt (site C) waits for both
        var d1 = await w.A.RecordAsync("transfer.dispatch", Guid.CreateVersion7(), new { item = "pipe", qty = 1m }, T0, Ct);
        var d2 = await w.B.RecordAsync("transfer.dispatch", Guid.CreateVersion7(), new { item = "pipe", qty = 1m }, T0, Ct);
        var both = Receipt("site-c", 1, [d1.OperationId, d2.OperationId]);
        var parkedBoth = (await w.Centre.ReceiveAsync(both, T0, Ct)).Own;
        var counter = await HoldAsync(w, "SELECT 1 FROM centre_counter FOR UPDATE");
        var t1 = w.Centre.ReceiveAsync(d1, T0, Ct);
        var t2 = w.Centre.ReceiveAsync(d2, T0, Ct);
        var waitingBoth = await WaitForLockWaitersAsync(w, 2);
        await ReleaseAsync(counter);
        await Task.WhenAll(t1, t2);
        var bothAfter = (await w.Centre.QueryOutcomeAsync(both.OperationId, Ct))!;

        // (c) the receipt is judged while its dependency's transaction is in flight (it sees "missing"), then the dependency commits
        var d3 = await w.A.RecordAsync("transfer.dispatch", Guid.CreateVersion7(), new { item = "pipe", qty = 1m }, T0, Ct);
        var counter2 = await HoldAsync(w, "SELECT 1 FROM centre_counter FOR UPDATE");
        var t3 = w.Centre.ReceiveAsync(d3, T0, Ct);
        var waitingD3 = await WaitForLockWaitersAsync(w, 1);
        var during = (await w.Centre.ReceiveAsync(Receipt("site-c", 2, [d3.OperationId]), T0, Ct)).Own;
        var d3Done = t3.IsCompleted;
        await ReleaseAsync(counter2);
        await t3;
        var duringAfter = (await w.Centre.QueryOutcomeAsync(during.OperationId, Ct))!;
        Log("S14 release on every verdict", $"(a) dependency {onReject.First(r => r.OperationId == badDispatch.OperationId).ReasonCode} -> waiting receipt released at once {released.Outcome}/{released.ReasonCode}, " +
            $"later receipt {late.Outcome}/{late.ReasonCode}, B document {(await w.B.DocAsync(waitingReceipt.OperationId, Ct)).State}; (b) receipt on 2 deps {parkedBoth.Outcome}, {waitingBoth} dependency commits blocked together, " +
            $"after both: {bothAfter.Outcome}; (c) receipt judged while its dependency was in flight (in flight={!d3Done}, {waitingD3} waiter): {during.Outcome}/{during.ReasonCode}, after the dependency committed: {duringAfter.Outcome}");

        Assert.Equal("schema_unsupported", onReject.First(r => r.OperationId == badDispatch.OperationId).ReasonCode);
        Assert.Equal(CentreResult.Rejected, released.Outcome);
        Assert.Equal("dependency_rejected", released.ReasonCode);
        Assert.Equal("dependency_rejected", late.ReasonCode);
        Assert.Equal("rejected", (await w.B.DocAsync(waitingReceipt.OperationId, Ct)).State);
        Assert.Equal("rejected", (await w.B.DocAsync(lateReceipt.OperationId, Ct)).State);
        Assert.Equal(CentreResult.Parked, parkedBoth.Outcome);
        Assert.Equal(2, waitingBoth);
        Assert.Equal(CentreResult.Committed, bothAfter.Outcome);
        Assert.False(d3Done);
        Assert.Equal("dependency_missing", during.ReasonCode);
        Assert.Equal(CentreResult.Committed, duringAfter.Outcome);
        Assert.Equal(2, await CentreScalarAsync<long>(w, "SELECT count(*) FROM transfer_receipt"));
    }

    [Fact]
    public async Task S15_concurrent_re_evaluation_applies_a_parked_doc_edit_and_approval_exactly_once_and_the_effect_ledger_blocks_a_bypass()
    {
        await using var w = await NewWorldAsync();
        var record = Guid.CreateVersion7();
        await w.Centre.ExecAsync("INSERT INTO record_owner (record_id, owner_site, body) VALUES (@r, 'site-b', 'v1')", Ct, ("r", record));
        await w.Centre.ExecAsync("INSERT INTO authority VALUES ('site-a', 10000, @e)", Ct, ("e", T0.AddHours(-1)));
        var approval = await w.A.RecordAsync("approval.apply", Guid.CreateVersion7(), new { amount = 500m }, T0, Ct);
        var edit = await w.B.RecordAsync("doc.edit", record, new { body = "edited by B" }, T0, Ct, schemaVersion: 4);
        await SyncSpikeDriver.PushAsync(w.A, w.Centre, T0, Ct);
        await SyncSpikeDriver.PushAsync(w.B, w.Centre, T0, Ct);
        await w.Centre.ExecAsync("UPDATE authority SET expires_at = @e WHERE site_id = 'site-a'", Ct, ("e", T0.AddDays(30)));

        var upgraded = new SyncCentre(w.CentreSource) { SchemaVersion = 4 };
        var cursors = await HoldAsync(w, "SELECT 1 FROM site_cursor FOR UPDATE");
        var runs = Enumerable.Range(0, 8).Select(_ => upgraded.ReevaluateParkedAsync(T0, Ct)).ToArray();
        var waiting = await WaitForLockWaitersAsync(w, 8);
        await ReleaseAsync(cursors);
        var results = (await Task.WhenAll(runs)).SelectMany(r => r).ToList();

        var version = await CentreScalarAsync<int>(w, "SELECT version FROM record_owner WHERE record_id = @r", ("r", record));
        var approvals = await CentreScalarAsync<long>(w, "SELECT count(*) FROM approval");
        var verdicts = await CentreScalarAsync<long>(w, "SELECT count(*) FROM outbound_result WHERE outcome = 'committed' AND operation_id IN (@a, @e)", ("a", approval.OperationId), ("e", edit.OperationId));
        var skippedBefore = upgraded.SkippedReapplies;

        // bypass the state machine on purpose: put the committed edit back into "waiting" and judge it again; only the ledger stands in the way
        await w.Centre.ExecAsync("UPDATE inbox SET outcome = 'parked', parked_kind = 'wait', committed_seq = NULL WHERE operation_id = @o", Ct, ("o", edit.OperationId));
        await upgraded.ReevaluateParkedAsync(T0, Ct);
        var versionAfterBypass = await CentreScalarAsync<int>(w, "SELECT version FROM record_owner WHERE record_id = @r", ("r", record));
        Log("S15 concurrent re-evaluation", $"{waiting} re-evaluations blocked on the cursors then released together: committed verdicts {results.Count(r => r.Outcome == CentreResult.Committed)}, " +
            $"record version {version}, doc_edit rows {await CentreScalarAsync<long>(w, "SELECT count(*) FROM doc_edit")}, approval rows {approvals}, verdict messages {verdicts}, skipped re-applies {skippedBefore}; " +
            $"after a forced re-judge of the committed edit: version {versionAfterBypass}, skipped re-applies {upgraded.SkippedReapplies}");

        Assert.True(waiting >= 8);
        Assert.Equal(2, results.Count(r => r.Outcome == CentreResult.Committed));
        Assert.Equal(2, version);
        Assert.Equal(1, approvals);
        Assert.Equal(2, verdicts);
        Assert.Equal(0, skippedBefore);
        Assert.Equal(2, versionAfterBypass);
        Assert.Equal(1, upgraded.SkippedReapplies);
        Assert.Equal(1, await CentreScalarAsync<long>(w, "SELECT count(*) FROM doc_edit"));
    }

    [Fact]
    public async Task S16_an_operation_on_a_record_the_centre_does_not_have_is_rejected_record_not_found()
    {
        await using var w = await NewWorldAsync();
        var commitment = await w.A.RecordAsync("commitment.add", Guid.CreateVersion7(), new { amount = 10m }, T0, Ct);
        var edit = await w.A.RecordAsync("doc.edit", Guid.CreateVersion7(), new { body = "x" }, T0, Ct);
        await SyncSpikeDriver.PushAsync(w.A, w.Centre, T0, Ct);
        await SyncSpikeDriver.PullAsync(w.A, w.Centre, Ct);
        var c = await w.A.DocAsync(commitment.OperationId, Ct);
        var e = await w.A.DocAsync(edit.OperationId, Ct);
        Log("S16 record_not_found", $"commitment on an unknown budget line: {c.State} '{c.Reason}'; edit of an unknown record: {e.State}; commitment rows {await CentreScalarAsync<long>(w, "SELECT count(*) FROM commitment")}");

        Assert.Equal("rejected", c.State);
        Assert.Equal("rejected", e.State);
        Assert.Equal(2, await CentreScalarAsync<long>(w, "SELECT count(*) FROM inbox WHERE reason_code = 'record_not_found'"));
        Assert.Contains("السجل غير موجود", c.Reason, StringComparison.Ordinal);
        Assert.Equal(0, await CentreScalarAsync<long>(w, "SELECT count(*) FROM commitment"));
    }

    [Fact]
    public async Task S17_a_step_that_keeps_meeting_40P01_is_retried_a_bounded_number_of_times_then_ends_in_an_exception_with_an_owner()
    {
        await using var w = await NewWorldAsync();
        var op = await w.A.RecordAsync("time.entry", Guid.CreateVersion7(), new { hours = 1m }, T0, Ct);
        w.Centre.FaultInjector = (point, o, _, _) => point == FaultPoint.Judge && o.OperationId == op.OperationId ? Task.FromException(Injected40P01()) : Task.CompletedTask;
        var thrown = await Assert.ThrowsAsync<SyncRetryExhaustedException>(() => w.Centre.ReceiveAsync(op, T0, Ct));
        var owner = await CentreScalarAsync<string>(w, "SELECT owner_role FROM exception_item WHERE kind = 'retry_exhausted' AND operation_id = @o", ("o", op.OperationId));
        var kept = (await w.Centre.QueryOutcomeAsync(op.OperationId, Ct))!;
        var retriesExhausted = w.Centre.Retries;

        w.Centre.FaultInjector = (point, _, attempt, _) => point == FaultPoint.Judge && attempt <= 2 ? Task.FromException(Injected40P01()) : Task.CompletedTask;
        var resent = await w.Centre.ReceiveAsync(op, T0, Ct);
        var retriesAfterResend = w.Centre.Retries;

        // the store step (before the operation is in the inbox) exhausts too: its exception item still names the operation
        var unstored = await w.A.RecordAsync("time.entry", Guid.CreateVersion7(), new { hours = 2m }, T0, Ct);
        w.Centre.FaultInjector = (point, o, _, _) => point == FaultPoint.Store && o.OperationId == unstored.OperationId ? Task.FromException(Injected40P01()) : Task.CompletedTask;
        var storeThrown = await Assert.ThrowsAsync<SyncRetryExhaustedException>(() => w.Centre.ReceiveAsync(unstored, T0, Ct));
        var storeItemOp = await CentreScalarAsync<Guid>(w, "SELECT operation_id FROM exception_item WHERE id = @i", ("i", storeThrown.ExceptionItemId));
        var nullIds = await CentreScalarAsync<long>(w, "SELECT count(*) FROM exception_item WHERE operation_id IS NULL");
        Log("S17 bounded retry (injected 40P01 only)", $"always 40P01 in the judging step: {retriesExhausted} attempts then {thrown.GetType().Name}, exception item owner {owner}, operation kept {kept.Outcome}/{kept.ReasonCode}; " +
            $"resent with 2 failures then success: {resent.Own.Outcome}, total retries {retriesAfterResend}, time rows {await CentreScalarAsync<long>(w, "SELECT count(*) FROM time_entry")}; " +
            $"always 40P01 in the store step: exception item operation_id matches={storeItemOp == unstored.OperationId}, items with NULL operation_id {nullIds}, stored {await w.Centre.QueryOutcomeAsync(unstored.OperationId, Ct) is not null}");

        Assert.Equal(SyncCentre.MaxAttempts, retriesExhausted);
        Assert.Equal("sync_operator", owner);
        Assert.Equal(CentreResult.Parked, kept.Outcome);
        Assert.True(resent.Duplicate);
        Assert.Equal(CentreResult.Committed, resent.Own.Outcome);
        Assert.Equal(SyncCentre.MaxAttempts + 2, retriesAfterResend);
        Assert.Equal(1, await CentreScalarAsync<long>(w, "SELECT count(*) FROM time_entry"));
        Assert.Equal(unstored.OperationId, storeItemOp);
        Assert.Equal(0, nullIds);
        Assert.Null(await w.Centre.QueryOutcomeAsync(unstored.OperationId, Ct));
    }

    [Fact]
    public async Task S18_dependents_of_an_operation_refused_at_delivery_are_rejected_at_once_not_at_the_ttl()
    {
        await using var w = await NewWorldAsync();
        var first = Direct("site-a", 1, "time.entry", "{\"hours\": 1}");
        var dispatch = Direct("site-a", 1, "transfer.dispatch", "{\"item\": \"pipe\", \"qty\": 1}"); // the same seq again: a site restored from a backup
        var waiting = Receipt("site-b", 1, [dispatch.OperationId]);

        var parked = (await w.Centre.ReceiveAsync(waiting, T0, Ct)).Own;
        await w.Centre.ReceiveAsync(first, T0, Ct);
        var refused = await w.Centre.ReceiveAsync(dispatch, T0, Ct);
        var released = refused.Results.SingleOrDefault(r => r.OperationId == waiting.OperationId);
        var later = (await w.Centre.ReceiveAsync(Receipt("site-b", 2, [dispatch.OperationId]), T0, Ct)).Own;
        var altered = (await w.Centre.ReceiveAsync(dispatch with { PayloadJson = "{\"item\": \"pipe\", \"qty\": 2}" }, T0, Ct)).Own;
        var expired = await w.Centre.ExpireParkedAsync(T0.AddDays(30), TimeSpan.FromMinutes(30), Ct);
        Log("S18 refused dependency", $"receipt first {parked.Outcome}/{parked.ReasonCode}; dependency refused at delivery {refused.Own.Outcome}/{refused.Own.ReasonCode} (stored={refused.Stored}); " +
            $"waiting receipt released in the same call {released?.Outcome}/{released?.ReasonCode}; receipt arriving after the refusal {later.Outcome}/{later.ReasonCode}; " +
            $"dependency resent with another body {altered.ReasonCode}, its inbox rows {await CentreScalarAsync<long>(w, "SELECT count(*) FROM inbox WHERE operation_id = @o", ("o", dispatch.OperationId))}; " +
            $"exception items {await CentreScalarAsync<long>(w, "SELECT count(*) FROM exception_item")}, parked left for the ttl {expired.Count}, receipts {await CentreScalarAsync<long>(w, "SELECT count(*) FROM transfer_receipt")}");

        Assert.Equal("dependency_missing", parked.ReasonCode);
        Assert.False(refused.Stored);
        Assert.Equal("seq_reused", refused.Own.ReasonCode);
        Assert.NotNull(released);
        Assert.Equal(CentreResult.Rejected, released.Outcome);
        Assert.Equal("dependency_rejected", released.ReasonCode);
        Assert.Equal("dependency_rejected", (await w.Centre.QueryOutcomeAsync(waiting.OperationId, Ct))!.ReasonCode);
        Assert.Equal("dependency_rejected", later.ReasonCode);
        Assert.Equal("idempotency_key_reused", altered.ReasonCode);
        Assert.Equal(0, await CentreScalarAsync<long>(w, "SELECT count(*) FROM inbox WHERE operation_id = @o", ("o", dispatch.OperationId)));
        Assert.Empty(expired);
        Assert.Equal(0, await CentreScalarAsync<long>(w, "SELECT count(*) FROM exception_item"));
        Assert.Equal(0, await CentreScalarAsync<long>(w, "SELECT count(*) FROM transfer_receipt"));
    }

    /// <summary>
    /// The lost wake-up, made deterministic: the injector runs between depends_committed's read (dependency missing) and that transaction's commit,
    /// and delivers the dependency to completion there. The dependency's wake-up query runs while the receipt is still 'gap' in committed state, so it
    /// misses it. Only the re-check in a new transaction releases it; the control with the re-check off shows the receipt left parked.
    /// </summary>
    [Fact]
    public async Task S19_a_dependency_that_commits_between_the_dependents_read_and_its_commit_is_caught_by_the_recheck_and_lost_without_it()
    {
        var on = await LostWakeUpAsync(recheck: true);
        var off = await LostWakeUpAsync(recheck: false);
        Log("S19 lost wake-up", $"dependency committed inside the dependent's open transaction: wake-up reached the receipt with re-check {on.WokeByDependency}, without {off.WokeByDependency}; " +
            $"re-check on: receipt {on.Final.Outcome}/{on.Final.ReasonCode}, re-check releases {on.RecheckReleases}, receipts {on.Receipts}; " +
            $"re-check off (control): receipt {off.Final.Outcome}/{off.Final.ReasonCode}, receipts {off.Receipts}, after ReevaluateParked {off.AfterReevaluate}");

        Assert.False(on.WokeByDependency);
        Assert.False(off.WokeByDependency);
        Assert.Equal(CentreResult.Committed, on.DispatchOutcome);
        Assert.Equal(CentreResult.Committed, on.Final.Outcome);
        Assert.Equal(1, on.RecheckReleases);
        Assert.Equal(1, on.Receipts);
        Assert.Equal(CentreResult.Parked, off.Final.Outcome);
        Assert.Equal("dependency_missing", off.Final.ReasonCode);
        Assert.Equal(0, off.RecheckReleases);
        Assert.Equal(0, off.Receipts);
        Assert.Equal(CentreResult.Committed, off.AfterReevaluate);
    }

    private sealed record LostWakeUp(string DispatchOutcome, bool WokeByDependency, CentreResult Final, long RecheckReleases, long Receipts, string? AfterReevaluate);

    private async Task<LostWakeUp> LostWakeUpAsync(bool recheck)
    {
        await using var w = await NewWorldAsync();
        w.Centre.RecheckFreshDependencyWaits = recheck;
        var dispatch = Direct("site-a", 1, "transfer.dispatch", "{\"item\": \"pipe\", \"qty\": 1}");
        var receipt = Receipt("site-b", 1, [dispatch.OperationId]);
        ReceiveOutcome? delivered = null;
        w.Centre.FaultInjector = async (point, o, _, ct) =>
        {
            if (point == FaultPoint.AfterDependencyRead && o.OperationId == receipt.OperationId && delivered is null)
            {
                delivered = await w.Centre.ReceiveAsync(dispatch, T0, ct);
            }
        };

        await w.Centre.ReceiveAsync(receipt, T0, Ct);
        w.Centre.FaultInjector = null;
        var final = (await w.Centre.QueryOutcomeAsync(receipt.OperationId, Ct))!;
        var receipts = await CentreScalarAsync<long>(w, "SELECT count(*) FROM transfer_receipt");
        var releases = w.Centre.RecheckReleases;
        string? afterReevaluate = null;
        if (!recheck)
        {
            await w.Centre.ReevaluateParkedAsync(T0, Ct);
            afterReevaluate = (await w.Centre.QueryOutcomeAsync(receipt.OperationId, Ct))!.Outcome;
        }

        return new LostWakeUp(delivered!.Own.Outcome, delivered.Results.Any(r => r.OperationId == receipt.OperationId), final, releases, receipts, afterReevaluate);
    }

    private static PostgresException Injected40P01() => new("deadlock detected (injected)", "ERROR", "ERROR", PostgresErrorCodes.DeadlockDetected);

    private static SyncOperation Direct(string site, long seq, string kind, string payload) =>
        new(Guid.CreateVersion7(), site, seq, kind, Guid.CreateVersion7(), payload, [], "none", SyncSpikeRegistry.Accept, SyncSpikeRegistry.CurrentSchemaVersion, T0);

    private static SyncOperation Receipt(string site, long seq, Guid[] dependsOn) =>
        new(Guid.CreateVersion7(), site, seq, "transfer.receive", Guid.CreateVersion7(), "{\"qty\": 1, \"item\": \"pipe\"}", dependsOn, "depends_committed", SyncSpikeRegistry.Park,
            SyncSpikeRegistry.CurrentSchemaVersion, T0);
}
