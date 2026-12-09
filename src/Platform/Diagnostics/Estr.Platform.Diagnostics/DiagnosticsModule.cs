using Estr.Platform.Diagnostics.Application;
using Estr.Platform.Diagnostics.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace Estr.Platform.Diagnostics;

public static class DiagnosticsModule
{
    public static IServiceCollection AddDiagnosticsModule(this IServiceCollection services)
    {
        services.AddSingleton<IPingStore, NpgsqlPingStore>();
        services.AddSingleton<CreatePingHandler>();
        services.AddSingleton<GetPingHandler>();
        return services;
    }
}
