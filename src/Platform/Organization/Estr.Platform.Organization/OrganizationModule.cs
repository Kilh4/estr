using Estr.Platform.Organization.Application;
using Estr.Platform.Organization.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace Estr.Platform.Organization;

public static class OrganizationModule
{
    public static IServiceCollection AddOrganizationModule(this IServiceCollection services)
    {
        services.AddSingleton<IOrganizationStore, NpgsqlOrganizationStore>();
        services.AddSingleton<OrganizationCommands>();
        services.AddSingleton<OrganizationQueries>();
        return services;
    }
}
