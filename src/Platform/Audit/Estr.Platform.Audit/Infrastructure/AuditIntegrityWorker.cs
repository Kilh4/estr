using Estr.Persistence;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Estr.Platform.Audit.Infrastructure;

/// <summary>
/// Runs the audit integrity check for every tenant on a schedule (daily by default), anchoring each clean head outside the
/// database. A failing check is logged as an error and recorded; the exception queue picks it up in slice 14.
/// </summary>
public sealed class AuditIntegrityWorker(AuditIntegrity integrity, TenantDirectory tenants, TimeSpan every, ILogger<AuditIntegrityWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(every);
        do
        {
            IReadOnlyList<TenantInfo> list;
            try
            {
                list = await tenants.ListAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Audit integrity: tenant list unavailable; will retry");
                continue;
            }

            foreach (var tenant in list)
            {
                try
                {
                    var report = await integrity.DailyAsync(tenant, stoppingToken);
                    if (!report.Ok)
                    {
                        logger.LogError("Audit integrity FAILED for tenant {Tenant}: {Count} finding(s), run {Run}", tenant.Code, report.Findings.Count, report.RunId);
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Audit integrity run crashed for tenant {Tenant}; will retry next time", tenant.Code);
                }
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
