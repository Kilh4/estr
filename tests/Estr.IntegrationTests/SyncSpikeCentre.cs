using System.Data;
using System.Diagnostics;
using System.Text.Json;
using Npgsql;
using NpgsqlTypes;

namespace Estr.IntegrationTests;

/// <summary>What one call to the centre did: the verdicts it produced (the operation's own, plus any it released) and whether it was a replay.</summary>
public sealed record ReceiveOutcome(bool Duplicate, bool Stored, IReadOnlyList<CentreResult> Results, CentreResult Own);

/// <summary>Where <see cref="SyncCentre.FaultInjector"/> is called: in the store step, in a judging step, and in a judging step right after depends_committed read its dependencies.</summary>
public enum FaultPoint
{
    Store,
    Judge,
    AfterDependencyRead,
}

/// <summary>A centre step hit 40P01/40001 on every one of its bounded attempts. An exception item with an owner was raised; the operation stays stored.</summary>
public sealed class SyncRetryExhaustedException : Exception
{
    public SyncRetryExhaustedException()
    {
    }

    public SyncRetryExhaustedException(string message)
        : base(message)
    {
    }

    public SyncRetryExhaustedException(string message, Exception inner)
        : base(message, inner)
    {
    }

    public long ExceptionItemId { get; init; }
}

/// <summary>
/// The centre's apply path: idempotent inbox, per-site resequencer by seq, registered dependency_check, merge_policy, committed_seq.
/// Every transaction is READ COMMITTED (pinned explicitly) and judges at most ONE operation. Its lock order is fixed:
/// the site's cursor row, then that operation's inbox row, then at most one domain row (budget line, stock item, period, authority
/// or owned record), then the committed_seq counter last (ADR-016 rule 4). With one domain row per transaction no cycle can form.
/// A step that still meets 40P01/40001 is retried a bounded number of times, then ends in an exception item with an owner.
/// </summary>
public sealed class SyncCentre(NpgsqlDataSource db)
{
    public const int MaxAttempts = 5;

    private long maxGapQueue;
    private long retries;
    private long skippedReapplies;
    private long maxStepMicros;
    private long recheckReleases;

    /// <summary>The newest schema_version this centre understands; the oldest it still accepts is two behind (N, N-1, N-2).</summary>
    public int SchemaVersion { get; set; } = SyncSpikeRegistry.CurrentSchemaVersion;

    /// <summary>
    /// true: committed_seq comes from a counter row updated last in the transaction (gapless, equals commit order, serialises every applier).
    /// false: from a PostgreSQL sequence (no serialisation, but numbers can be skipped and a later number can become visible before an earlier one).
    /// Measured both ways in SyncSpikeLoadTests.
    /// </summary>
    public bool GaplessCommittedSeq { get; set; } = true;

    /// <summary>
    /// Test hook, called inside a centre transaction at a <see cref="FaultPoint"/> with the operation and the attempt number (from 1). It can throw
    /// (an injected 40P01) or do other work while the transaction is open (a concurrent commit between a read and this commit).
    /// </summary>
    public Func<FaultPoint, SyncOperation, int, CancellationToken, Task>? FaultInjector { get; set; }

    /// <summary>true (production): a fresh dependency_missing wait is re-checked once in a new transaction. false only to show the lost wake-up it closes.</summary>
    public bool RecheckFreshDependencyWaits { get; set; } = true;

    /// <summary>Re-checks of a fresh dependency wait that ended in a terminal verdict, i.e. that released an operation no wake-up reached.</summary>
    public long RecheckReleases => Interlocked.Read(ref recheckReleases);

    public long MaxGapQueue => Interlocked.Read(ref maxGapQueue);

    /// <summary>Attempts that failed with 40P01 or 40001 and were retried (or exhausted).</summary>
    public long Retries => Interlocked.Read(ref retries);

    /// <summary>Times an effect was not applied because the effect ledger already held its operation_id. Zero unless the state machine was bypassed.</summary>
    public long SkippedReapplies => Interlocked.Read(ref skippedReapplies);

    /// <summary>Longest single centre transaction (one operation) seen so far, in microseconds.</summary>
    public long MaxStepMicros => Interlocked.Read(ref maxStepMicros);

    private sealed record Verdict(string Outcome, string? ParkedKind, string? Code, string? Link, string? Correction = null, bool Holds = false)
    {
        public bool Terminal => Outcome is CentreResult.Committed or CentreResult.Compensated or CentreResult.Rejected;
    }

    private sealed record Effect(string? Link, string? Correction);

    private sealed record Step(SyncOperation Op, Verdict Verdict, bool Advanced);

    private sealed record Stored(bool Duplicate, bool InInbox, CentreResult? Own);

    private sealed record LockedRow(Guid Id, long Seq, string Outcome, string? ParkedKind, string? Code, long? ExceptionId);

    private enum WorkKind
    {
        Drain,
        Judge,
        Recheck,
    }

    private sealed record Work(WorkKind Kind, string SiteId, Guid? OperationId);

    private sealed class Trace
    {
        public string? SiteId { get; set; }

        public Guid? OperationId { get; set; }
    }

    private sealed class Run(NpgsqlConnection conn, NpgsqlTransaction tx, DateTimeOffset now, int attempt, Trace trace, CancellationToken ct)
    {
        public NpgsqlConnection Conn { get; } = conn;

        public NpgsqlTransaction Tx { get; } = tx;

        public DateTimeOffset Now { get; } = now;

        public int Attempt { get; } = attempt;

        public Trace Trace { get; } = trace;

        public CancellationToken Ct { get; } = ct;

        public List<CentreResult> Emitted { get; } = [];
    }

    // ---- public surface -------------------------------------------------------------------------------------------------------

    public async Task<ReceiveOutcome> ReceiveAsync(SyncOperation op, DateTimeOffset now, CancellationToken ct)
    {
        var results = new List<CentreResult>();
        var stored = await InStepAsync(run => StoreInAsync(run, op), now, op.SiteId, results, ct);
        if (!stored.InInbox)
        {
            if (!stored.Duplicate && stored.Own!.Outcome == CentreResult.Rejected)
            {
                // refused at delivery (seq_reused, idempotency_key_reused, operation_id_conflict): that operation_id is final, release its dependents now
                await SettleAsync(await DependentsAsync(op.OperationId, ct), now, results, ct);
            }

            return new ReceiveOutcome(stored.Duplicate, false, results, stored.Own!);
        }

        await SettleAsync([new Work(WorkKind.Drain, op.SiteId, null)], now, results, ct);
        var own = results.LastOrDefault(r => r.OperationId == op.OperationId && r.Scope == CentreResult.OperationScope)
                  ?? await QueryOutcomeAsync(op.OperationId, ct)
                  ?? throw new InvalidOperationException("stored operation vanished");
        return new ReceiveOutcome(stored.Duplicate, true, results, own);
    }

    /// <summary>The stored verdict, or null if the centre never stored the operation. A site whose connection was cut after sending asks this before re-sending.</summary>
    public async Task<CentreResult?> QueryOutcomeAsync(Guid operationId, CancellationToken ct)
    {
        await using var cmd = db.CreateCommand(
            "SELECT site_id, outcome, reason_code, reason, link, committed_seq, correction::text FROM inbox WHERE operation_id = @o");
        cmd.Parameters.AddWithValue("o", operationId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct)
            ? new CentreResult(Guid.Empty, operationId, r.GetString(0), r.GetString(1), Str(r, 2), Str(r, 3), Str(r, 4), r.IsDBNull(5) ? null : r.GetInt64(5),
                CentreResult.OperationScope, Str(r, 6))
            : null;
    }

    /// <summary>Re-judges every operation that waits for something (a dependency, a renewed authority, a centre upgrade), then re-drives every site's head.</summary>
    public async Task<IReadOnlyList<CentreResult>> ReevaluateParkedAsync(DateTimeOffset now, CancellationToken ct)
    {
        var work = (await WaitingAsync("SELECT site_id, operation_id FROM inbox WHERE parked_kind = 'wait' ORDER BY site_id, seq", null, ct))
            .Select(w => new Work(WorkKind.Judge, w.SiteId, w.Id)).ToList();
        await using (var cmd = db.CreateCommand("SELECT site_id FROM site_cursor ORDER BY site_id"))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
        {
            while (await r.ReadAsync(ct))
            {
                work.Add(new Work(WorkKind.Drain, r.GetString(0), null));
            }
        }

        var results = new List<CentreResult>();
        await SettleAsync(work, now, results, ct);
        return results;
    }

    /// <summary>Parked longer than <paramref name="ttl"/>: raise an exception item with an owner. The operation stays parked; nothing is dropped.</summary>
    public async Task<IReadOnlyList<CentreResult>> ExpireParkedAsync(DateTimeOffset now, TimeSpan ttl, CancellationToken ct)
    {
        var due = await WaitingAsync(
            "SELECT site_id, operation_id FROM inbox WHERE outcome = 'parked' AND exception_id IS NULL AND received_at + @ttl <= @now ORDER BY site_id, seq",
            [("ttl", ttl), ("now", now)], ct);
        var results = new List<CentreResult>();
        foreach (var (site, id) in due)
        {
            await InStepAsync(run => ExpireOneInAsync(run, site, id), now, site, results, ct);
        }

        return results;
    }

    public async Task<IReadOnlyList<CentreResult>> PullResultsAsync(string siteId, CancellationToken ct)
    {
        await using var cmd = db.CreateCommand(
            "SELECT message_id, operation_id, outcome, reason_code, reason, link, committed_seq, scope, correction::text FROM outbound_result WHERE site_id = @s AND NOT delivered ORDER BY n");
        cmd.Parameters.AddWithValue("s", siteId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var list = new List<CentreResult>();
        while (await r.ReadAsync(ct))
        {
            list.Add(new CentreResult(r.GetGuid(0), r.GetGuid(1), siteId, r.GetString(2), Str(r, 3), Str(r, 4), Str(r, 5), r.IsDBNull(6) ? null : r.GetInt64(6),
                r.GetString(7), Str(r, 8)));
        }

        return list;
    }

    public async Task MarkDeliveredAsync(IEnumerable<Guid> messageIds, CancellationToken ct)
    {
        await using var cmd = db.CreateCommand("UPDATE outbound_result SET delivered = true WHERE message_id = ANY(@m)");
        cmd.Parameters.AddWithValue("m", messageIds.ToArray());
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<(long Count, string Hash)> InboxDigestAsync(string siteId, CancellationToken ct)
    {
        await using var cmd = db.CreateCommand(
            "SELECT count(*), COALESCE(encode(sha256(convert_to(string_agg(operation_id::text || ':' || seq::text, ',' ORDER BY seq), 'UTF8')), 'hex'), '') FROM inbox WHERE site_id = @s");
        cmd.Parameters.AddWithValue("s", siteId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        await r.ReadAsync(ct);
        return (r.GetInt64(0), r.GetString(1));
    }

    public async Task<T> ScalarAsync<T>(string sql, CancellationToken ct, params (string Name, object? Value)[] args)
    {
        await using var cmd = db.CreateCommand(sql);
        foreach (var (name, value) in args)
        {
            cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        return (T)(await cmd.ExecuteScalarAsync(ct))!;
    }

    public async Task ExecAsync(string sql, CancellationToken ct, params (string Name, object? Value)[] args)
    {
        await using var cmd = db.CreateCommand(sql);
        foreach (var (name, value) in args)
        {
            cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        await cmd.ExecuteNonQueryAsync(ct);
    }

    // ---- one transaction per step, bounded retry ------------------------------------------------------------------------------

    private async Task<T> InStepAsync<T>(Func<Run, Task<T>> body, DateTimeOffset now, string siteId, List<CentreResult> results, CancellationToken ct)
    {
        var trace = new Trace { SiteId = siteId };
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                var (value, emitted) = await OneTransactionAsync(body, now, attempt, trace, ct);
                results.AddRange(emitted);
                return value;
            }
            catch (PostgresException e) when (e.SqlState is PostgresErrorCodes.DeadlockDetected or PostgresErrorCodes.SerializationFailure)
            {
                Interlocked.Increment(ref retries);
                if (attempt >= MaxAttempts)
                {
                    throw await RetryExhaustedAsync(trace, e, now, ct);
                }
            }
        }
    }

    private async Task<(T Value, List<CentreResult> Emitted)> OneTransactionAsync<T>(Func<Run, Task<T>> body, DateTimeOffset now, int attempt, Trace trace, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        await using var conn = await db.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var run = new Run(conn, tx, now, attempt, trace, ct);
        var value = await body(run);
        await tx.CommitAsync(ct);
        RaiseMax(ref maxStepMicros, SyncSpikeDriver.Micros(sw));
        return (value, run.Emitted);
    }

    private async Task<SyncRetryExhaustedException> RetryExhaustedAsync(Trace trace, PostgresException last, DateTimeOffset now, CancellationToken ct)
    {
        await using var cmd = db.CreateCommand(
            "INSERT INTO exception_item (operation_id, site_id, kind, reason, owner_role, raised_at) VALUES (@o, @s, 'retry_exhausted', @r, 'sync_operator', @t) RETURNING id");
        cmd.Parameters.AddWithValue("o", (object?)trace.OperationId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("s", (object?)trace.SiteId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("r", SyncSpikeMessages.For("retry_exhausted"));
        cmd.Parameters.AddWithValue("t", now);
        var id = (long)(await cmd.ExecuteScalarAsync(ct))!;
        return new SyncRetryExhaustedException($"centre step for site {trace.SiteId} op {trace.OperationId} failed {MaxAttempts} times with {last.SqlState}; exception item {id} (owner sync_operator)", last)
        {
            ExceptionItemId = id,
        };
    }

    /// <summary>Runs work until nothing is left: drains a site head by head, re-judges dependents of every terminal verdict, re-checks a fresh dependency wait once.</summary>
    private async Task SettleAsync(IEnumerable<Work> initial, DateTimeOffset now, List<CentreResult> results, CancellationToken ct)
    {
        var queue = new Queue<Work>(initial);
        while (queue.TryDequeue(out var w))
        {
            if (w.Kind == WorkKind.Drain)
            {
                await DrainSiteAsync(w.SiteId, queue, now, results, ct);
                continue;
            }

            var step = await InStepAsync(run => JudgeStepInAsync(run, w.SiteId, w.OperationId), now, w.SiteId, results, ct);
            if (step is not null)
            {
                await FollowAsync(step, queue, w.Kind == WorkKind.Recheck, false, ct);
            }
        }
    }

    private async Task DrainSiteAsync(string siteId, Queue<Work> queue, DateTimeOffset now, List<CentreResult> results, CancellationToken ct)
    {
        while (await InStepAsync(run => JudgeStepInAsync(run, siteId, null), now, siteId, results, ct) is { } step)
        {
            await FollowAsync(step, queue, false, true, ct);
            if (!step.Advanced)
            {
                break;
            }
        }
    }

    /// <summary>
    /// After a step has COMMITTED: a terminal verdict (committed, compensated or rejected) re-judges everything that waits on it; a fresh
    /// dependency wait is re-checked once in a new transaction. Together they close the lost wake-up: whichever of the dependency's commit and
    /// the dependent's park commits last, the check that follows it sees both. A held head that was released re-drives its site.
    /// </summary>
    private async Task FollowAsync(Step step, Queue<Work> queue, bool isRecheck, bool fromDrain, CancellationToken ct)
    {
        if (step.Verdict.Terminal)
        {
            if (isRecheck)
            {
                Interlocked.Increment(ref recheckReleases);
            }

            foreach (var work in await DependentsAsync(step.Op.OperationId, ct))
            {
                queue.Enqueue(work);
            }
        }
        else if (step.Verdict.Code == "dependency_missing" && !isRecheck && RecheckFreshDependencyWaits)
        {
            queue.Enqueue(new Work(WorkKind.Recheck, step.Op.SiteId, step.Op.OperationId));
        }

        if (step.Advanced && !fromDrain)
        {
            queue.Enqueue(new Work(WorkKind.Drain, step.Op.SiteId, null));
        }
    }

    private async Task<List<Work>> DependentsAsync(Guid operationId, CancellationToken ct) =>
        (await WaitingAsync("SELECT site_id, operation_id FROM inbox WHERE parked_kind = 'wait' AND depends_on @> ARRAY[@d]::uuid[] ORDER BY site_id, seq",
            [("d", operationId)], ct)).Select(w => new Work(WorkKind.Judge, w.SiteId, w.Id)).ToList();

    private async Task InjectAsync(FaultPoint point, Run run, SyncOperation op)
    {
        if (FaultInjector is { } inject)
        {
            await inject(point, op, run.Attempt, run.Ct);
        }
    }

    // ---- store: idempotency, refusals, resequencer ------------------------------------------------------------------------------

    private async Task<Stored> StoreInAsync(Run run, SyncOperation op)
    {
        run.Trace.OperationId = op.OperationId;
        var next = await LockCursorAsync(run, op.SiteId);
        await InjectAsync(FaultPoint.Store, run, op);
        var fp = op.Fingerprint();
        if (await ClassifyExistingAsync(run, op, fp) is { } existing)
        {
            return existing;
        }

        if (await FindRefusalAsync(run, op, fp) is { } prior)
        {
            return new Stored(true, false, prior);
        }

        // an operation_id refused before (with another body) stays refused: it never enters the inbox later, so dependents may treat it as final
        var refusedFrom = await ScalarNullableStringAsync(run, "SELECT min(site_id) FROM rejection_log WHERE operation_id = @o", ("o", op.OperationId));
        if (refusedFrom is not null)
        {
            return await RefuseAsync(run, op, fp, refusedFrom == op.SiteId ? "idempotency_key_reused" : "operation_id_conflict", null);
        }

        if (op.Seq < next || await ScalarLongAsync(run, "SELECT count(*) FROM inbox WHERE site_id = @s AND seq = @q", ("s", op.SiteId), ("q", op.Seq)) > 0)
        {
            var free = await ScalarLongAsync(run, "SELECT GREATEST(@n, COALESCE(max(seq), 0) + 1) FROM inbox WHERE site_id = @s", ("n", next), ("s", op.SiteId));
            return await RefuseAsync(run, op, fp, "seq_reused", $"next_seq/{free}");
        }

        if (!await InsertGapRowAsync(run, op, fp))
        {
            // another site's transaction stored the same operation_id first (we waited on its unique key): a verdict, not a primary-key error
            return await ClassifyExistingAsync(run, op, fp) ?? throw new InvalidOperationException("inbox insert conflicted with nothing");
        }

        if (op.Seq > next)
        {
            await EmitAsync(run, op.SiteId, op.OperationId, new Verdict(CentreResult.Parked, "gap", "gap", null), null);
            RaiseMax(ref maxGapQueue, await ScalarLongAsync(run, "SELECT count(*) FROM inbox WHERE site_id = @s AND parked_kind = 'gap'", ("s", op.SiteId)));
        }

        return new Stored(false, true, null);
    }

    private static async Task<Stored?> ClassifyExistingAsync(Run run, SyncOperation op, string fp)
    {
        await using var cmd = Cmd(run, "SELECT site_id, fingerprint FROM inbox WHERE operation_id = @o", ("o", op.OperationId));
        string site, storedFp;
        await using (var r = await cmd.ExecuteReaderAsync(run.Ct))
        {
            if (!await r.ReadAsync(run.Ct))
            {
                return null;
            }

            (site, storedFp) = (r.GetString(0), r.GetString(1));
        }

        if (site == op.SiteId && storedFp == fp)
        {
            return new Stored(true, true, null);
        }

        return await FindRefusalAsync(run, op, fp) is { } prior
            ? new Stored(true, false, prior)
            : await RefuseAsync(run, op, fp, site == op.SiteId ? "idempotency_key_reused" : "operation_id_conflict", null);
    }

    private static async Task<CentreResult?> FindRefusalAsync(Run run, SyncOperation op, string fp)
    {
        await using var cmd = Cmd(run, "SELECT message_id, reason_code, reason, link FROM rejection_log WHERE operation_id = @o AND site_id = @s AND fingerprint = @f",
            ("o", op.OperationId), ("s", op.SiteId), ("f", fp));
        await using var r = await cmd.ExecuteReaderAsync(run.Ct);
        return await r.ReadAsync(run.Ct)
            ? new CentreResult(r.GetGuid(0), op.OperationId, op.SiteId, CentreResult.Rejected, r.GetString(1), r.GetString(2), Str(r, 3), null, CentreResult.DeliveryScope)
            : null;
    }

    /// <summary>A delivery that never enters the inbox is still stored (rejection_log) with a written reason and sent back to the site.</summary>
    private static async Task<Stored> RefuseAsync(Run run, SyncOperation op, string fp, string code, string? link)
    {
        var result = new CentreResult(Guid.CreateVersion7(), op.OperationId, op.SiteId, CentreResult.Rejected, code, SyncSpikeMessages.For(code), link, null, CentreResult.DeliveryScope);
        await ExecAsync(run,
            "INSERT INTO rejection_log (message_id, operation_id, site_id, seq, fingerprint, reason_code, reason, link, received_at) VALUES (@m, @o, @s, @q, @f, @c, @r, @l, @t)",
            ("m", result.MessageId), ("o", op.OperationId), ("s", op.SiteId), ("q", op.Seq), ("f", fp), ("c", code), ("r", result.Reason), ("l", link), ("t", run.Now));
        await InsertOutboundAsync(run, result);
        return new Stored(false, false, result);
    }

    // ---- judge one operation ----------------------------------------------------------------------------------------------------

    /// <summary>
    /// One transaction: lock the cursor, lock the operation's inbox row FOR UPDATE and skip it unless it still waits, judge, write the verdict,
    /// move the cursor if this was the site's head and it does not hold the site's order. <paramref name="operationId"/> null = the site's head.
    /// </summary>
    private async Task<Step?> JudgeStepInAsync(Run run, string siteId, Guid? operationId)
    {
        var next = await LockCursorAsync(run, siteId);
        var row = await LockRowAsync(run, siteId, next, operationId);
        if (row?.ParkedKind is null || (row.Seq != next && row.ParkedKind == "gap"))
        {
            return null; // already decided by someone else, or its predecessor has not arrived
        }

        var op = await LoadAsync(run, row.Id);
        run.Trace.OperationId = op.OperationId;
        await InjectAsync(FaultPoint.Judge, run, op);

        var verdict = await JudgeAsync(run, op);
        var committedSeq = verdict.Outcome is CentreResult.Committed or CentreResult.Compensated ? await NextCommittedSeqAsync(run) : (long?)null;
        await WriteVerdictAsync(run, op.OperationId, verdict, committedSeq);
        if (row.Outcome + ":" + row.Code != verdict.Outcome + ":" + verdict.Code)
        {
            await EmitAsync(run, op.SiteId, op.OperationId, verdict, committedSeq);
        }

        var advance = row.Seq == next && !(verdict.ParkedKind == "wait" && verdict.Holds);
        if (advance)
        {
            await ExecAsync(run, "UPDATE site_cursor SET next_seq = @n WHERE site_id = @s", ("n", next + 1), ("s", siteId));
        }

        return new Step(op, verdict, advance);
    }

    private static async Task<LockedRow?> LockRowAsync(Run run, string siteId, long next, Guid? operationId)
    {
        await using var cmd = operationId is null
            ? Cmd(run, "SELECT operation_id, seq, outcome, parked_kind, reason_code, exception_id FROM inbox WHERE site_id = @s AND seq = @q AND parked_kind IS NOT NULL FOR UPDATE",
                ("s", siteId), ("q", next))
            : Cmd(run, "SELECT operation_id, seq, outcome, parked_kind, reason_code, exception_id FROM inbox WHERE operation_id = @o FOR UPDATE", ("o", operationId));
        await using var r = await cmd.ExecuteReaderAsync(run.Ct);
        return await r.ReadAsync(run.Ct)
            ? new LockedRow(r.GetGuid(0), r.GetInt64(1), r.GetString(2), Str(r, 3), Str(r, 4), r.IsDBNull(5) ? null : r.GetInt64(5))
            : null;
    }

    private static async Task WriteVerdictAsync(Run run, Guid id, Verdict v, long? committedSeq)
    {
        await using var cmd = Cmd(run,
            "UPDATE inbox SET outcome = @o, parked_kind = @pk, holds_order = @h, reason_code = @c, reason = @r, link = @l, correction = @x, committed_seq = @cs WHERE operation_id = @id",
            ("o", v.Outcome), ("pk", v.ParkedKind), ("h", v.Holds), ("c", v.Code), ("r", v.Code is null ? null : SyncSpikeMessages.For(v.Code)), ("l", v.Link),
            ("cs", committedSeq), ("id", id));
        cmd.Parameters.Add(new NpgsqlParameter("x", NpgsqlDbType.Jsonb) { Value = (object?)v.Correction ?? DBNull.Value });
        await cmd.ExecuteNonQueryAsync(run.Ct);
    }

    private static async Task<CentreResult?> ExpireOneInAsync(Run run, string siteId, Guid id)
    {
        run.Trace.OperationId = id;
        await LockCursorAsync(run, siteId);
        var row = await LockRowAsync(run, siteId, 0, id);
        if (row is null || row.Outcome != CentreResult.Parked || row.ExceptionId is not null)
        {
            return null;
        }

        var exceptionId = await RaiseExceptionAsync(run, id, siteId, "parked_expired", "parked_expired", "data_steward");
        await ExecAsync(run, "UPDATE inbox SET exception_id = @e WHERE operation_id = @o", ("e", exceptionId), ("o", id));
        return await EmitAsync(run, siteId, id, new Verdict(CentreResult.Parked, row.ParkedKind, "parked_expired", $"exception/{exceptionId}"), null);
    }

    /// <summary>
    /// Ok applies. Wait parks. A transient failure parks only under policy park. A permanent failure is compensated under policy compensate and
    /// rejected under every other policy, accept included: accept never applies a failed check (and the registry only allows accept with check none).
    /// </summary>
    private async Task<Verdict> JudgeAsync(Run run, SyncOperation op)
    {
        if (Validate(op) is { } invalid)
        {
            return invalid;
        }

        var kind = SyncSpikeRegistry.Get(op.Kind);
        var check = await CheckAsync(run, kind.DependencyCheck, op);
        if (kind.DependencyCheck == "depends_committed")
        {
            await InjectAsync(FaultPoint.AfterDependencyRead, run, op);
        }

        if (check.State == CheckState.Ok)
        {
            var e = await ApplyAsync(run, op, false);
            return new Verdict(CentreResult.Committed, null, null, e.Link, e.Correction);
        }

        if (check.State == CheckState.Wait || (check.State == CheckState.FailTransient && kind.MergePolicy == SyncSpikeRegistry.Park))
        {
            return new Verdict(CentreResult.Parked, "wait", check.Code, null, null, kind.HoldsSiteOrder);
        }

        if (check.State == CheckState.FailPermanent && kind.MergePolicy == SyncSpikeRegistry.Compensate)
        {
            var e = await ApplyAsync(run, op, true);
            return new Verdict(CentreResult.Compensated, null, check.Code, e.Link, e.Correction);
        }

        return new Verdict(CentreResult.Rejected, null, check.Code, null);
    }

    private Verdict? Validate(SyncOperation op)
    {
        if (!SyncSpikeRegistry.Kinds.TryGetValue(op.Kind, out var kind))
        {
            return new Verdict(CentreResult.Rejected, null, "kind_not_registered", null);
        }

        if (kind.DependencyCheck != op.DependencyCheck || kind.MergePolicy != op.MergePolicy)
        {
            return new Verdict(CentreResult.Rejected, null, "policy_mismatch", null);
        }

        if (op.SchemaVersion < SchemaVersion - 2)
        {
            return new Verdict(CentreResult.Rejected, null, "schema_unsupported", null);
        }

        // the centre cannot read a newer operation, so it cannot know what later ones rest on: it always holds the site's order
        return op.SchemaVersion > SchemaVersion ? new Verdict(CentreResult.Parked, "wait", "awaiting_upgrade", null, null, true) : null;
    }

    // ---- registered dependency_check names ------------------------------------------------------------------------------------

    private static async Task<CheckResult> CheckAsync(Run run, string name, SyncOperation op)
    {
        using var json = JsonDocument.Parse(op.PayloadJson);
        var p = json.RootElement;
        return name switch
        {
            "none" => CheckResult.Pass,
            "stock_non_negative" => await StockNonNegativeAsync(run, p),
            "budget_available" => await BudgetAvailableAsync(run, op, p),
            "period_open" => await PeriodOpenAsync(run, p),
            "authority_valid" => await AuthorityValidAsync(run, op, p),
            "depends_committed" => await DependsCommittedAsync(run, op),
            "owner_is_site" => await OwnerIsSiteAsync(run, op),
            _ => throw new InvalidOperationException($"dependency_check '{name}' is not in the registry"),
        };
    }

    private static async Task<CheckResult> StockNonNegativeAsync(Run run, JsonElement p)
    {
        var item = p.GetProperty("item").GetString()!;
        await ExecAsync(run, "INSERT INTO stock_balance VALUES (@i, 0) ON CONFLICT DO NOTHING", ("i", item));
        var qty = await ScalarDecimalAsync(run, "SELECT qty FROM stock_balance WHERE item = @i FOR UPDATE", ("i", item));
        return qty >= p.GetProperty("qty").GetDecimal() ? CheckResult.Pass : new CheckResult(CheckState.FailPermanent, "stock_negative");
    }

    private static async Task<CheckResult> BudgetAvailableAsync(Run run, SyncOperation op, JsonElement p)
    {
        var available = await ScalarNullableDecimalAsync(run, "SELECT limit_amount - committed FROM budget_line WHERE record_id = @r FOR UPDATE", ("r", op.RecordId));
        if (available is null)
        {
            return new CheckResult(CheckState.FailPermanent, "record_not_found");
        }

        return available >= p.GetProperty("amount").GetDecimal() ? CheckResult.Pass : new CheckResult(CheckState.FailPermanent, "budget_exceeded");
    }

    /// <summary>FOR SHARE: a period close (UPDATE of the row) waits for in-flight payments and they wait for it, so no payment slips past a close.</summary>
    private static async Task<CheckResult> PeriodOpenAsync(Run run, JsonElement p)
    {
        var closed = await ScalarNullableBoolAsync(run, "SELECT closed FROM fiscal_period WHERE period = @p FOR SHARE", ("p", p.GetProperty("period").GetString()!));
        return closed == false ? CheckResult.Pass : new CheckResult(CheckState.FailPermanent, "period_closed");
    }

    private static async Task<CheckResult> AuthorityValidAsync(Run run, SyncOperation op, JsonElement p)
    {
        await using var cmd = Cmd(run, "SELECT limit_amount, expires_at FROM authority WHERE site_id = @s FOR SHARE", ("s", op.SiteId));
        await using var r = await cmd.ExecuteReaderAsync(run.Ct);
        if (!await r.ReadAsync(run.Ct) || r.GetFieldValue<DateTimeOffset>(1) <= run.Now)
        {
            return new CheckResult(CheckState.FailTransient, "authority_expired");
        }

        return p.GetProperty("amount").GetDecimal() <= r.GetDecimal(0) ? CheckResult.Pass : new CheckResult(CheckState.FailPermanent, "above_authority_limit");
    }

    /// <summary>
    /// A rejected dependency is decided at once (dependency_rejected), whether the inbox judged it or it was refused at delivery and only the
    /// rejection_log holds it (an operation_id refused once never enters the inbox later). Terminal states never change, so reading them unlocked is safe.
    /// </summary>
    private static async Task<CheckResult> DependsCommittedAsync(Run run, SyncOperation op)
    {
        var waiting = false;
        foreach (var dep in op.DependsOn)
        {
            var outcome = await ScalarStringAsync(run,
                "SELECT COALESCE((SELECT outcome FROM inbox WHERE operation_id = @d), (SELECT 'rejected' FROM rejection_log WHERE operation_id = @d LIMIT 1), 'missing')", ("d", dep));
            if (outcome == CentreResult.Rejected)
            {
                return new CheckResult(CheckState.FailPermanent, "dependency_rejected");
            }

            waiting |= outcome is "missing" or CentreResult.Parked;
        }

        return waiting ? new CheckResult(CheckState.Wait, "dependency_missing") : CheckResult.Pass;
    }

    private static async Task<CheckResult> OwnerIsSiteAsync(Run run, SyncOperation op)
    {
        var owner = await ScalarNullableStringAsync(run, "SELECT owner_site FROM record_owner WHERE record_id = @r FOR UPDATE", ("r", op.RecordId));
        return owner == op.SiteId ? CheckResult.Pass : new CheckResult(CheckState.FailPermanent, owner is null ? "record_not_found" : "ownership_violation");
    }

    // ---- effects: claimed once per operation_id in effect_ledger, then append-only facts and additive deltas ---------------------

    private async Task<Effect> ApplyAsync(Run run, SyncOperation op, bool compensating)
    {
        if (await ExecCountAsync(run, "INSERT INTO effect_ledger VALUES (@o, @k) ON CONFLICT DO NOTHING", ("o", op.OperationId), ("k", op.Kind)) == 0)
        {
            Interlocked.Increment(ref skippedReapplies);
            return new Effect(null, null); // this operation_id already had its effect: a second application is a no-op by design
        }

        var effect = SyncSpikeEffects.Get(op.Kind);
        using var json = JsonDocument.Parse(op.PayloadJson);
        var writer = new EffectWriter(op.Kind, effect.Shapes, (sql, args) => ExecCountAsync(run, sql, args), (sql, args) => ScalarObjectAsync(run, sql, args));
        var result = await effect.Apply(new EffectContext(op, json.RootElement, compensating, run.Now, writer));
        return new Effect(result.Link, result.Correction);
    }

    // ---- storage helpers --------------------------------------------------------------------------------------------------------

    private static async Task<long> LockCursorAsync(Run run, string siteId)
    {
        await ExecAsync(run, "INSERT INTO site_cursor (site_id) VALUES (@s) ON CONFLICT DO NOTHING", ("s", siteId));
        return await ScalarLongAsync(run, "SELECT next_seq FROM site_cursor WHERE site_id = @s FOR UPDATE", ("s", siteId));
    }

    private static async Task<bool> InsertGapRowAsync(Run run, SyncOperation op, string fp)
    {
        await using var cmd = Cmd(run,
            "INSERT INTO inbox (operation_id, site_id, seq, kind, record_id, payload, depends_on, dependency_check, merge_policy, schema_version, created_at, fingerprint, received_at, outcome, parked_kind) " +
            "VALUES (@o, @s, @q, @k, @r, @p, @d, @c, @m, @v, @t, @f, @n, 'parked', 'gap') ON CONFLICT DO NOTHING",
            ("o", op.OperationId), ("s", op.SiteId), ("q", op.Seq), ("k", op.Kind), ("r", op.RecordId), ("d", op.DependsOn), ("c", op.DependencyCheck),
            ("m", op.MergePolicy), ("v", op.SchemaVersion), ("t", op.CreatedAt), ("f", fp), ("n", run.Now));
        cmd.Parameters.Add(new NpgsqlParameter("p", NpgsqlDbType.Jsonb) { Value = op.PayloadJson });
        return await cmd.ExecuteNonQueryAsync(run.Ct) == 1;
    }

    private static async Task<SyncOperation> LoadAsync(Run run, Guid id)
    {
        await using var cmd = Cmd(run,
            "SELECT site_id, seq, kind, record_id, payload::text, depends_on, dependency_check, merge_policy, schema_version, created_at FROM inbox WHERE operation_id = @o", ("o", id));
        await using var r = await cmd.ExecuteReaderAsync(run.Ct);
        await r.ReadAsync(run.Ct);
        return new SyncOperation(id, r.GetString(0), r.GetInt64(1), r.GetString(2), r.GetGuid(3), r.GetString(4), r.GetFieldValue<Guid[]>(5), r.GetString(6),
            r.GetString(7), r.GetInt32(8), r.GetFieldValue<DateTimeOffset>(9));
    }

    private async Task<List<(string SiteId, Guid Id)>> WaitingAsync(string sql, (string Name, object? Value)[]? args, CancellationToken ct)
    {
        await using var cmd = db.CreateCommand(sql);
        foreach (var (name, value) in args ?? [])
        {
            cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        await using var r = await cmd.ExecuteReaderAsync(ct);
        var list = new List<(string, Guid)>();
        while (await r.ReadAsync(ct))
        {
            list.Add((r.GetString(0), r.GetGuid(1)));
        }

        return list;
    }

    private static async Task<long> RaiseExceptionAsync(Run run, Guid operationId, string siteId, string kind, string reasonCode, string ownerRole) =>
        await ScalarLongAsync(run, "INSERT INTO exception_item (operation_id, site_id, kind, reason, owner_role, raised_at) VALUES (@o, @si, @k, @r, @w, @t) RETURNING id",
            ("o", operationId), ("si", siteId), ("k", kind), ("r", SyncSpikeMessages.For(reasonCode)), ("w", ownerRole), ("t", run.Now));

    private async Task<long> NextCommittedSeqAsync(Run run) =>
        await ScalarLongAsync(run, GaplessCommittedSeq
            ? "UPDATE centre_counter SET last_committed_seq = last_committed_seq + 1 RETURNING last_committed_seq"
            : "SELECT nextval('committed_seq_alt')");

    private static async Task<CentreResult> EmitAsync(Run run, string siteId, Guid operationId, Verdict v, long? committedSeq)
    {
        var result = new CentreResult(Guid.CreateVersion7(), operationId, siteId, v.Outcome, v.Code, v.Code is null ? null : SyncSpikeMessages.For(v.Code), v.Link, committedSeq,
            CentreResult.OperationScope, v.Correction);
        await InsertOutboundAsync(run, result);
        return result;
    }

    private static async Task InsertOutboundAsync(Run run, CentreResult result)
    {
        await using var cmd = Cmd(run,
            "INSERT INTO outbound_result (message_id, site_id, operation_id, outcome, reason_code, reason, link, committed_seq, scope, correction) VALUES (@m, @s, @o, @oc, @c, @r, @l, @cs, @sc, @x)",
            ("m", result.MessageId), ("s", result.SiteId), ("o", result.OperationId), ("oc", result.Outcome), ("c", result.ReasonCode), ("r", result.Reason), ("l", result.Link),
            ("cs", result.CommittedSeq), ("sc", result.Scope));
        cmd.Parameters.Add(new NpgsqlParameter("x", NpgsqlDbType.Jsonb) { Value = (object?)result.CorrectionJson ?? DBNull.Value });
        await cmd.ExecuteNonQueryAsync(run.Ct);
        run.Emitted.Add(result);
    }

    private static void RaiseMax(ref long field, long value)
    {
        long seen;
        while (value > (seen = Interlocked.Read(ref field)))
        {
            Interlocked.CompareExchange(ref field, value, seen);
        }
    }

    private static string? Str(NpgsqlDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);

    private static NpgsqlCommand Cmd(Run run, string sql, params (string Name, object? Value)[] args)
    {
        var cmd = new NpgsqlCommand(sql, run.Conn, run.Tx);
        foreach (var (name, value) in args)
        {
            cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        return cmd;
    }

    private static async Task ExecAsync(Run run, string sql, params (string Name, object? Value)[] args) => await ExecCountAsync(run, sql, args);

    private static async Task<int> ExecCountAsync(Run run, string sql, params (string Name, object? Value)[] args)
    {
        await using var cmd = Cmd(run, sql, args);
        return await cmd.ExecuteNonQueryAsync(run.Ct);
    }

    private static async Task<object?> ScalarObjectAsync(Run run, string sql, (string Name, object? Value)[] args)
    {
        await using var cmd = Cmd(run, sql, args);
        var v = await cmd.ExecuteScalarAsync(run.Ct);
        return v is DBNull ? null : v;
    }

    private static async Task<long> ScalarLongAsync(Run run, string sql, params (string Name, object? Value)[] args) => (long)(await ScalarObjectAsync(run, sql, args))!;

    private static async Task<decimal> ScalarDecimalAsync(Run run, string sql, params (string Name, object? Value)[] args) => (decimal)(await ScalarObjectAsync(run, sql, args))!;

    private static async Task<decimal?> ScalarNullableDecimalAsync(Run run, string sql, params (string Name, object? Value)[] args) => (decimal?)await ScalarObjectAsync(run, sql, args);

    private static async Task<bool?> ScalarNullableBoolAsync(Run run, string sql, params (string Name, object? Value)[] args) => (bool?)await ScalarObjectAsync(run, sql, args);

    private static async Task<string> ScalarStringAsync(Run run, string sql, params (string Name, object? Value)[] args) => (string)(await ScalarObjectAsync(run, sql, args))!;

    private static async Task<string?> ScalarNullableStringAsync(Run run, string sql, params (string Name, object? Value)[] args) => (string?)await ScalarObjectAsync(run, sql, args);
}

/// <summary>Arabic reasons that say what to do next (AGENTS.md). The code is for machines, the message for the person at the site.</summary>
public static class SyncSpikeMessages
{
    private static readonly Dictionary<string, string> Table = new(StringComparer.Ordinal)
    {
        ["budget_exceeded"] = "المتاح في بند الموازنة أقل من المبلغ المطلوب. اطلب زيادة البند من مدير المشروع ثم أعد الإرسال.",
        ["period_closed"] = "الفترة المالية مقفلة ولا يُسجَّل فيها هذا الدفع. ارفع الطلب إلى المحاسب لفتح الفترة، أو سجّله في الفترة الحالية.",
        ["above_authority_limit"] = "المبلغ يتجاوز حد التفويض الموقّع للموقع. ارفع الطلب إلى المركز للاعتماد.",
        ["authority_expired"] = "انتهى تفويض الموقع. اطلب تجديده من المركز وسيُستكمل الاعتماد تلقائيًا بعد التجديد. العمليات التالية من الموقع تنتظره.",
        ["dependency_missing"] = "تنتظر هذه العملية عملية من موقع آخر لم تصل بعد. لا إجراء مطلوب الآن.",
        ["dependency_rejected"] = "العملية التي تعتمد عليها رُفضت. راجع سبب رفضها ثم أنشئ عملية جديدة.",
        ["ownership_violation"] = "هذا السجل يملكه موقع آخر ولا يجوز لهذا الموقع تعديله. أرسل طلب تعديل إلى الموقع المالك.",
        ["record_not_found"] = "السجل غير موجود في المركز. تأكد من مزامنة بيانات الأساس ثم أعد الإرسال.",
        ["stock_negative"] = "رصيد المركز لا يغطي الصرف. سُجّل الصرف وأُضيف قيد تصحيح، وأُنشئ استثناء لأمين المخزن لمراجعته.",
        ["kind_not_registered"] = "نوع العملية غير مسجل في المركز. لا يُقبل تعديل مباشر لمبلغ، أرسل عملية إضافة بدلًا منه.",
        ["policy_mismatch"] = "سياسة الدمج أو فحص التبعية في العملية لا يطابق سجل المركز. حدّث تطبيق الموقع.",
        ["schema_unsupported"] = "إصدار المخطط أقدم من المدعوم. حدّث تطبيق الموقع ثم أعد الإرسال.",
        ["awaiting_upgrade"] = "إصدار المخطط أحدث من إصدار المركز. تنتظر العملية ترقية المركز ولا إجراء مطلوب منك.",
        ["idempotency_key_reused"] = "مفتاح العملية استُعمل سابقًا بمحتوى مختلف. أنشئ عملية جديدة بمفتاح جديد.",
        ["operation_id_conflict"] = "معرّف العملية مستعمل لعملية من موقع آخر. أنشئ عملية جديدة بمعرّف جديد وأبلغ الدعم الفني.",
        ["seq_reused"] = "رقم التسلسل مستعمل أو سبق تجاوزه، وغالبًا استُعيد الموقع من نسخة احتياطية. ضُبط عدّاد الموقع على الرقم التالي في المركز؛ أنشئ العملية من جديد.",
        ["gap"] = "تنتظر هذه العملية وصول العمليات السابقة لها في تسلسل الموقع. لا إجراء مطلوب.",
        ["parked_expired"] = "طال انتظار هذه العملية. رُفع استثناء لمسؤول البيانات لمعالجتها.",
        ["retry_exhausted"] = "تعذر تطبيق العملية في المركز بعد عدة محاولات بسبب تعارض أقفال. رُفع استثناء لمشغّل المزامنة، والعملية محفوظة ولن تُفقد.",
    };

    public static string For(string code) => Table.TryGetValue(code, out var m) ? m : throw new InvalidOperationException($"no Arabic message for reason '{code}'");
}
