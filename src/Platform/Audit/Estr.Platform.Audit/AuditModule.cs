using System.Globalization;
using Estr.Persistence;
using Estr.Platform.Audit.Application;
using Estr.Platform.Audit.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Estr.Platform.Audit;

public static class AuditModule
{
    /// <summary>
    /// Configuration: Estr:Audit:AnchorDirectory and Estr:Audit:AnchorKeyFile (ADR-020). This registers the check and the queries only;
    /// the daily loop is added by <see cref="AddAuditIntegrityWorker"/> in the host that runs background work.
    /// </summary>
    public static IServiceCollection AddAuditModule(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        services.AddSingleton(new AuditIntegrityOptions(configuration["Estr:Audit:AnchorDirectory"], configuration["Estr:Audit:AnchorKeyFile"]));
        services.AddSingleton<IAuditStore, NpgsqlAuditStore>();
        services.AddSingleton<AuditQueries>();
        services.AddSingleton<AuditRunLock>();
        services.AddSingleton<AuditIntegrity>();
        services.AddSingleton<IAuditIntegrityChecks>(sp => sp.GetRequiredService<AuditIntegrity>());
        return services;
    }

    /// <summary>The daily-run switch inside the API process (default true); with <c>Estr:Workers:InProcess=false</c> the API never runs it.</summary>
    public const string WorkerSetting = "Estr:Audit:Worker";

    public static bool EnabledInProcess(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        return WorkerSettings.InProcess(configuration) && configuration.GetValue(WorkerSetting, defaultValue: true);
    }

    /// <summary>
    /// Registers the daily integrity loop (Estr:Audit:IntegrityEveryHours, default 24). The schedule is validated here, so a bad value stops the host at startup.
    /// Needs <see cref="AddAuditModule"/> and the Access module registered first.
    /// </summary>
    public static IServiceCollection AddAuditIntegrityWorker(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var schedule = Schedule(configuration);
        services.AddHostedService(sp => new AuditIntegrityWorker(
            sp.GetRequiredService<AuditIntegrity>(), sp.GetRequiredService<TenantDirectory>(), schedule, sp.GetRequiredService<IWorkerPulse>(),
            sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ILogger<AuditIntegrityWorker>>()));
        return services;
    }

    /// <summary>Retry delay after a failed run (default 5 minutes, never more than the period).</summary>
    public static readonly TimeSpan DefaultRetryAfter = TimeSpan.FromMinutes(5);

    /// <summary>Grace added to the period before the worker counts as stale (default 30 minutes: covers several retries and a long run).</summary>
    public static readonly TimeSpan DefaultGrace = TimeSpan.FromMinutes(30);

    /// <summary>The period, the retry delay and the liveness grace of the integrity loop.</summary>
    public static AuditSchedule Schedule(IConfiguration configuration)
    {
        var every = IntegrityInterval(configuration);
        return new AuditSchedule(every, every < DefaultRetryAfter ? every : DefaultRetryAfter, DefaultGrace);
    }

    /// <summary>The setting that sets the period between integrity runs, in hours.</summary>
    public const string IntegrityEveryHoursSetting = "Estr:Audit:IntegrityEveryHours";

    /// <summary>
    /// Longest period allowed: one week. The audit chain is the evidence of who did what; a gap longer than a week between checks would let tampering
    /// stand for days, and the daily default already leaves a day of margin.
    /// </summary>
    public const decimal MaxIntegrityHours = 168m;

    /// <summary>Shortest period allowed: one minute. A smaller one would make the worker re-verify the chain continuously.</summary>
    public static readonly TimeSpan MinIntegrityInterval = TimeSpan.FromMinutes(1);

    /// <summary>
    /// The period between integrity runs: <c>Estr:Audit:IntegrityEveryHours</c> as an exact decimal number of hours (default 24), computed in ticks, never in floating point.
    /// A value that is not a number, is zero or negative, is below one minute or above <see cref="MaxIntegrityHours"/> stops the host at startup with a message that names the
    /// setting and says what to do.
    /// </summary>
    public static TimeSpan IntegrityInterval(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var raw = configuration[IntegrityEveryHoursSetting];
        if (string.IsNullOrWhiteSpace(raw))
        {
            return TimeSpan.FromHours(24);
        }

        if (!decimal.TryParse(raw, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out var hours))
        {
            throw InvalidInterval(raw);
        }

        if (hours <= 0m || hours > MaxIntegrityHours)
        {
            throw InvalidInterval(raw);
        }

        var interval = TimeSpan.FromTicks((long)(hours * TimeSpan.TicksPerHour));
        return interval >= MinIntegrityInterval ? interval : throw InvalidInterval(raw);
    }

    private static InvalidOperationException InvalidInterval(string raw) =>
        new($"الإعداد {IntegrityEveryHoursSetting} قيمته '{raw}' وهي غير صالحة. اكتب عددًا موجبًا من الساعات بين دقيقة واحدة (نحو 0.017) و{MaxIntegrityHours:0} ساعة (مثل 24)، أو احذف الإعداد ليُستعمل الافتراضي 24، ثم أعد تشغيل الخادم.");
}
