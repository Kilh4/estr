using Estr.Application;
using Estr.Platform.Access.Application;
using Estr.Platform.Access.Contracts;
using Estr.Platform.Access.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace Estr.Platform.Access;

public static class AccessModule
{
    /// <summary>Registers the access module and the one <see cref="IAccessGuard"/> the other modules use.</summary>
    public static IServiceCollection AddAccessModule(this IServiceCollection services)
    {
        services.AddSingleton<IAccessStore, NpgsqlAccessStore>();
        services.AddSingleton<IAccessGuard, AccessGuard>();
        services.AddSingleton<IRoleDirectory, RoleDirectory>();
        services.AddSingleton<AccessCommands>();
        services.AddSingleton<AccessQueries>();
        return services;
    }
}
