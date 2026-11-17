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
    /// Configuration: Estr:Audit:AnchorDirectory and Estr:Audit:AnchorKeyFile (ADR-020); Estr:Audit:Worker (default true) and
    /// Estr:Audit:IntegrityEveryHours (default 24) for the daily run.
    /// </summary>
    public static IServiceCollection AddAuditModule(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        services.AddSingleton(new AuditIntegrityOptions(configuration["Estr:Audit:AnchorDirectory"], configuration["Estr:Audit:AnchorKeyFile"]));
        services.AddSingleton<IAuditStore, NpgsqlAuditStore>();
        services.AddSingleton<AuditQueries>();
        services.AddSingleton<AuditIntegrity>();
        if (configuration.GetValue("Estr:Audit:Worker", defaultValue: true))
        {
            var every = TimeSpan.FromHours(configuration.GetValue("Estr:Audit:IntegrityEveryHours", defaultValue: 24.0));
            services.AddHostedService(sp => new AuditIntegrityWorker(
                sp.GetRequiredService<AuditIntegrity>(), sp.GetRequiredService<TenantDirectory>(), every, sp.GetRequiredService<ILogger<AuditIntegrityWorker>>()));
        }

        return services;
    }
}
