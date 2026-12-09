using Estr.Platform.Lists.Application;
using Estr.Platform.Lists.Contracts;
using Estr.Platform.Lists.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace Estr.Platform.Lists;

public static class ListsModule
{
    public static IServiceCollection AddListsModule(this IServiceCollection services)
    {
        services.AddSingleton<IListStore, NpgsqlListStore>();
        services.AddSingleton<IChoiceLists, ChoiceListsService>();
        services.AddSingleton<ListCommands>();
        services.AddSingleton<ListQueries>();
        return services;
    }
}
