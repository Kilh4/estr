using Estr.Platform.Workflow.Application;
using Estr.Platform.Workflow.Contracts;
using Estr.Platform.Workflow.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace Estr.Platform.Workflow;

public static class WorkflowModule
{
    public static IServiceCollection AddWorkflowModule(this IServiceCollection services)
    {
        services.AddSingleton<IWorkflowStore, NpgsqlWorkflowStore>();
        services.AddSingleton<WorkflowViews>();
        services.AddSingleton<ApprovalEngine>();
        services.AddSingleton<IApprovals>(sp => sp.GetRequiredService<ApprovalEngine>());
        services.AddSingleton<RouteCommands>();
        services.AddSingleton<GeneralRequestCommands>();
        services.AddSingleton<ExceptionCommands>();
        services.AddSingleton<WorkflowQueries>();
        return services;
    }
}
