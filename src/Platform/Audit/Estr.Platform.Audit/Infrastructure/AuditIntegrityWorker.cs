using Estr.Kernel;
using Estr.Persistence;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Estr.Platform.Audit.Infrastructure;

/// <summary>Period between full runs, the delay before retrying the tenants that failed, and the grace added to the period for liveness.</summary>
public sealed record AuditSchedule(TimeSpan Every, TimeSpan RetryAfter, TimeSpan Grace)
{
    /// <summary>The loop is alive while the last full success is younger than period + grace (and during the first run, for the grace).</summary>
    public TimeSpan HealthyFor => Every + Grace;

    /// <summary>
    /// When the next cycle starts: after a clean cycle, one period after the start of the last full cycle; after a failed one, soon
    /// (<see cref="RetryAfter"/>, never later than the next full run), so a passing failure does not leave a tenant unchecked for a day.
    /// </summary>
    public DateTimeOffset Next(DateTimeOffset fullCycleStart, DateTimeOffset now, bool failed)
    {
        var full = fullCycleStart + Every;
        if (!failed)
        {
            return full > now ? full : now;
        }

        var retry = now + RetryAfter;
        return retry < full ? retry : full;
    }
}

/// <summary>
/// Runs the audit integrity check for every tenant on a schedule (daily by default), anchoring each clean head outside the database.
/// A tenant whose run crashed is retried after <see cref="AuditSchedule.RetryAfter"/>, alone; a run that another process holds the
/// lock for counts as served. Findings are logged as errors and recorded, and named in the pulse; the exception queue picks them up
/// in slice 14 (TD-033).
/// </summary>
public sealed class AuditIntegrityWorker(
    AuditIntegrity integrity, TenantDirectory tenants, AuditSchedule schedule, IWorkerPulse pulse, TimeProvider clock, ILogger<AuditIntegrityWorker> logger) : BackgroundService
{
    public const string LoopName = "audit-integrity";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        pulse.Started(LoopName, schedule.Grace);
        var fullStart = clock.GetUtcNow();
        IReadOnlySet<string>? retryOnly = null;
        while (!stoppingToken.IsCancellationRequested)
        {
            var (cycle, failed) = await CycleAsync(retryOnly, stoppingToken);
            pulse.Report(cycle);
            var next = schedule.Next(fullStart, clock.GetUtcNow(), failed: !cycle.Succeeded);
            var fullDue = cycle.Succeeded || next >= fullStart + schedule.Every;
            // A failed tenant is retried alone; a failed tenant list, or a retry that reaches the next full run, runs everyone.
            retryOnly = fullDue || failed.Count == 0 ? null : failed;
            fullStart = fullDue ? next : fullStart;
            await Task.Delay(Max(next - clock.GetUtcNow(), TimeSpan.Zero), clock, stoppingToken);
        }
    }

    /// <summary>One pass over every tenant (or only <paramref name="only"/>, the tenants that failed last time). Returns the codes that failed.</summary>
    public async Task<(LoopCycle Cycle, IReadOnlySet<string> Failed)> CycleAsync(IReadOnlySet<string>? only, CancellationToken cancellationToken)
    {
        IReadOnlyList<TenantInfo> list;
        try
        {
            list = await tenants.ListAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Audit integrity: tenant list unavailable; retrying in {Retry}", schedule.RetryAfter);
            return (new LoopCycle(LoopName, clock.GetUtcNow(), false, 0, [new TenantFailure("*", ex.GetType().Name)], schedule.HealthyFor), new HashSet<string>());
        }

        var due = only is null ? list : list.Where(t => only.Contains(t.Code)).ToList();
        var failures = new List<TenantFailure>();
        var notes = new List<string>();
        foreach (var tenant in due)
        {
            await RunTenantAsync(tenant, failures, notes, cancellationToken);
        }

        // Stricter than the outbox: the check is the evidence of the chain, so one tenant left unchecked is not a success. A retry
        // pass that clears its tenants completes the full cycle it belongs to.
        var cycle = new LoopCycle(LoopName, clock.GetUtcNow(), failures.Count == 0, list.Count, failures, schedule.HealthyFor) { Notes = notes };
        return (cycle, failures.Select(f => f.Tenant).ToHashSet(StringComparer.Ordinal));
    }

    private async Task RunTenantAsync(TenantInfo tenant, List<TenantFailure> failures, List<string> notes, CancellationToken cancellationToken)
    {
        try
        {
            var report = await integrity.DailyAsync(tenant, cancellationToken);
            if (!report.Ok)
            {
                notes.Add($"{tenant.Code}: {report.Findings.Count} finding(s)");
                logger.LogError("Audit integrity FAILED for tenant {Tenant}: {Count} finding(s), run {Run}", tenant.Code, report.Findings.Count, report.RunId);
            }
        }
        catch (DomainException ex) when (ex.Code == AuditIntegrity.BusyCode)
        {
            logger.LogInformation("Audit integrity for tenant {Tenant} is running in another process; not run twice", tenant.Code);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Audit integrity run crashed for tenant {Tenant}; retrying in {Retry}", tenant.Code, schedule.RetryAfter);
            failures.Add(new TenantFailure(tenant.Code, ex.GetType().Name));
        }
    }

    private static TimeSpan Max(TimeSpan a, TimeSpan b) => a > b ? a : b;
}
