using Estr.Contracts.Abstractions;
using System.Text.Json;
using Estr.Application;
using Estr.Kernel;
using Estr.Persistence;
using Estr.Platform.Audit.Application;
using Estr.Platform.Audit.Contracts;
using Npgsql;

namespace Estr.Platform.Audit.Infrastructure;

/// <summary>
/// Where anchors go and which key signs them (ADR-020). Without a directory and a key the check still verifies the chain
/// inside the database, and says plainly that nothing outside it was compared.
/// </summary>
public sealed record AuditIntegrityOptions(string? AnchorDirectory, string? AnchorKeyFile)
{
    public bool Anchoring => !string.IsNullOrWhiteSpace(AnchorDirectory) && !string.IsNullOrWhiteSpace(AnchorKeyFile);
}

public sealed record FindingView(string Area, string Subject, string Problem);

public sealed record IntegrityReport(
    Guid RunId, DateTime RanAt, bool Ok, long LinesChecked, long HeadSeq, bool Anchoring, int AnchorsChecked, long? LastAnchoredSeq, long? AnchoredSeq,
    IReadOnlyList<FindingView> Findings);

/// <summary>
/// The audit integrity check (estr-sync-integrity §6): recompute the chain, compare it with every anchor outside the
/// database, and, for the daily run, anchor the current head only when everything agreed. Each run is recorded in
/// integrity_runs and in the audit log itself.
/// </summary>
public sealed class AuditIntegrity(
    IUnitOfWorkFactory units, TenantDirectory tenants, IAuditStore store, IAccessGuard access, AuditIntegrityOptions options, TimeProvider clock, AuditRunLock runLock)
{
    /// <summary>The refusal code when another process (a second worker, or the API and the worker) is running the check of this tenant now.</summary>
    public const string BusyCode = "audit.integrity.busy";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>A person's check: needs «audit.integrity.verify» over the company. Never writes an anchor.</summary>
    public Task<IntegrityReport> CheckAsync(ICommandContext context, CancellationToken cancellationToken) =>
        RunAsync(context, anchor: false, demand: true, cancellationToken);

    /// <summary>The daily run for one tenant, as a system process: check, then anchor the head if the check was clean.</summary>
    public Task<IntegrityReport> DailyAsync(TenantInfo tenant, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(tenant);
        return RunAsync(new SystemContext(tenant.Id, "audit-integrity"), anchor: true, demand: false, cancellationToken);
    }

    public async Task<IReadOnlyList<IntegrityRun>> RunsAsync(ICommandContext context, int limit, CancellationToken cancellationToken)
    {
        await using var unit = await units.BeginSnapshotAsync(context, cancellationToken);
        await access.DemandCompanyAsync(unit, context, AuditPermissions.IntegrityVerify, cancellationToken);
        return await store.RunsAsync(unit, Math.Clamp(limit, 1, 100), cancellationToken);
    }

    private async Task<IntegrityReport> RunAsync(ICommandContext context, bool anchor, bool demand, CancellationToken cancellationToken)
    {
        var tenant = await tenants.FindByIdAsync(context.Tenant, cancellationToken)
            ?? throw new InvalidOperationException($"Unknown tenant {context.Tenant}.");
        // One run per tenant at a time across every process: two runs could both see the head unanchored and write two anchors.
        await using var held = await runLock.TryAcquireAsync(tenant, cancellationToken)
            ?? throw new DomainException(BusyCode, "فحص سلامة سجل التدقيق لهذه المنشأة يعمل الآن في عملية أخرى. انتظر دقيقة ثم أعد الفحص، أو راجع نتيجته في قائمة الفحوص.");
        return await RunLockedAsync(context, tenant, anchor, demand, cancellationToken);
    }

    private async Task<IntegrityReport> RunLockedAsync(ICommandContext context, TenantInfo tenant, bool anchor, bool demand, CancellationToken cancellationToken)
    {
        var findings = new List<VerifyFinding>();
        List<AuditLine> lines;
        AuditHead? head;
        IReadOnlyList<(long Seq, DateTime RanAt)> recorded;
        await using (var snapshot = await units.BeginSnapshotAsync(context, cancellationToken))
        {
            if (demand)
            {
                await access.DemandCompanyAsync(snapshot, context, AuditPermissions.IntegrityVerify, cancellationToken);
            }

            var scope = (INpgsqlTransactionScope)snapshot;
            (lines, head) = await AuditLog.ReadChainAsync(scope.Connection, scope.Transaction, string.Empty, tenant.Id.Value, cancellationToken);
            findings.AddRange(AuditChainVerifier.Verify(tenant.Schema, tenant.Id.Value, lines, head));
            recorded = await store.AnchoredSeqsAsync(snapshot, cancellationToken);
        }

        var anchorsChecked = 0;
        long? lastAnchored = null;
        long? anchored = null;
        if (options.Anchoring)
        {
            var directory = new AuditAnchorDirectory(options.AnchorDirectory!);
            using var key = LoadKey(findings);
            if (key is not null)
            {
                var anchors = await directory.ReadAsync(tenant.Code, cancellationToken);
                anchorsChecked = anchors.Count;
                findings.AddRange(AuditAnchors.Check(tenant.Schema, tenant, lines, anchors, key));
                var verified = AuditAnchors.Verified(tenant, anchors, key);
                lastAnchored = verified.Select(a => (long?)a.Seq).Max();

                // An anchor the runs say they wrote must still be there: deleting one is how a rewrite would hide (finding 9c).
                var present = verified.Select(a => a.Seq).ToHashSet();
                foreach (var (seq, anchoredAt) in recorded.Where(r => !present.Contains(r.Seq)))
                {
                    findings.Add(new VerifyFinding("anchor", $"{tenant.Schema}#{seq}", $"the anchor of line {seq} written on {AuditChain.Timestamp(anchoredAt)} is missing from the anchor store"));
                }

                if (anchor && !key.CanSign)
                {
                    findings.Add(new VerifyFinding("anchor", "key", "the anchor key has no private part, so no anchor can be written: configure the signing key"));
                }
                else if (anchor && findings.Count == 0 && head is { Seq: > 0 } && head.Seq > (lastAnchored ?? 0))
                {
                    await directory.WriteAsync(AuditAnchors.Create(key, tenant, head, clock.GetUtcNow().UtcDateTime), cancellationToken);
                    anchored = head.Seq;
                }
            }
        }

        var ranAt = AuditChain.TruncateToMicroseconds(clock.GetUtcNow());
        var views = findings.Select(f => new FindingView(f.Area, f.Subject, f.Problem)).ToList();
        var run = new IntegrityRun(Guid.CreateVersion7(new DateTimeOffset(ranAt)), ranAt, context.Actor, views.Count == 0, lines.Count, head?.Seq ?? 0,
            options.Anchoring, anchorsChecked, anchored, JsonSerializer.Serialize(views, Json));
        await using (var unit = await units.BeginAsync(context, cancellationToken))
        {
            await store.InsertRunAsync(unit, run, cancellationToken);
            await unit.AuditAsync(new AuditEntry("audit.integrity.checked", "integrity_run", run.Id.ToString(),
                new { ok = run.Ok, lines = run.LinesChecked, head = run.HeadSeq, anchoring = run.Anchoring, anchors = anchorsChecked, anchored, findings = views.Count }), cancellationToken);
            await unit.CommitAsync(cancellationToken);
        }

        return new IntegrityReport(run.Id, ranAt, run.Ok, run.LinesChecked, run.HeadSeq, run.Anchoring, anchorsChecked, lastAnchored, anchored, views);
    }

    private AuditAnchorKey? LoadKey(List<VerifyFinding> findings)
    {
        try
        {
            return AuditAnchorKey.FromPemFile(options.AnchorKeyFile!);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or System.Security.Cryptography.CryptographicException)
        {
            findings.Add(new VerifyFinding("anchor", "key", $"the anchor key file cannot be read: {ex.GetType().Name}"));
            return null;
        }
    }
}

/// <summary>
/// A PostgreSQL session advisory lock per tenant around an integrity run, so that two workers, or the API and the worker, never run the
/// check of one tenant at the same time (two-int key space: class "AUDI", object hashtext(tenant id); never collides with the bigint locks).
/// The lock lives on its own pooled connection for the run and is released explicitly (and by the server if the process dies).
/// </summary>
public sealed class AuditRunLock(NpgsqlDataSource dataSource)
{
    public const int LockClass = 0x41554449; // "AUDI"

    /// <summary>The held lock, or null when another session holds it.</summary>
    public async Task<IAsyncDisposable?> TryAcquireAsync(TenantInfo tenant, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(tenant);
        var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        try
        {
            await using var cmd = new NpgsqlCommand("SELECT pg_try_advisory_lock(@c, hashtext(@t))", connection);
            cmd.Parameters.AddWithValue("c", LockClass);
            cmd.Parameters.AddWithValue("t", tenant.Id.ToString());
            if (await cmd.ExecuteScalarAsync(cancellationToken) is true)
            {
                return new Held(connection, tenant.Id.ToString());
            }
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }

        await connection.DisposeAsync();
        return null;
    }

    private sealed class Held(NpgsqlConnection connection, string tenant) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            try
            {
                await using var cmd = new NpgsqlCommand("SELECT pg_advisory_unlock(@c, hashtext(@t))", connection);
                cmd.Parameters.AddWithValue("c", LockClass);
                cmd.Parameters.AddWithValue("t", tenant);
                await cmd.ExecuteNonQueryAsync(CancellationToken.None);
            }
            finally
            {
                await connection.DisposeAsync();
            }
        }
    }
}
