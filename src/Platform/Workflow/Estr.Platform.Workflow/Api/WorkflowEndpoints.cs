using System.Text.Json;
using Estr.Platform.Workflow.Application;
using Estr.Platform.Workflow.Contracts;
using Estr.Web;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Estr.Platform.Workflow.Api;

public static class WorkflowEndpoints
{
    /// <summary>
    /// Routes are read by any signed-in user and changed with <c>workflow.routes.manage</c>. Requests are read under RLS;
    /// deciding needs <c>workflow.tasks.decide</c> plus the step's role; a general request needs <c>workflow.requests.create</c>.
    /// Every write needs an Idempotency-Key.
    /// </summary>
    public static IEndpointRouteBuilder MapWorkflow(this IEndpointRouteBuilder routes)
    {
        var read = routes.MapGroup("/v1/workflow").RequireEstrUser();

        routes.MapGet("/v1/screens/workflow.decision", () => Results.Json(DecisionScreen.Definition))
            .RequireEstrPermission(WorkflowPermissions.TasksDecide)
            .WithName("WorkflowGetDecisionScreen")
            .Produces<JsonElement>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        read.MapGet("/routes", async (HttpContext http, WorkflowQueries queries, CancellationToken cancellationToken) =>
        {
            var (types, list) = await queries.RoutesAsync(http.CommandContext(), cancellationToken);
            return Results.Ok(new WorkflowRoutesResponse(types, list));
        })
            .WithName("WorkflowListRoutes")
            .Produces<WorkflowRoutesResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        read.MapGet("/routes/{id:guid}", async (HttpContext http, Guid id, WorkflowQueries queries, CancellationToken cancellationToken) =>
            Results.Ok(await queries.RouteAsync(http.CommandContext(), id, cancellationToken)))
            .WithName("WorkflowGetRoute")
            .Produces<RouteDetailView>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        // Keyset pages of WorkflowQueries.InboxPageSize, oldest first; pass nextCursor back as ?cursor= for the next page.
        read.MapGet("/inbox", async (HttpContext http, string? cursor, WorkflowQueries queries, CancellationToken cancellationToken) =>
        {
            var page = await queries.InboxAsync(http.CommandContext(), cursor, cancellationToken);
            return Results.Ok(new WorkflowInboxResponse(page.Requests, page.NextCursor));
        })
            .WithName("WorkflowGetInbox")
            .Produces<WorkflowInboxResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        read.MapGet("/requests/mine", async (HttpContext http, WorkflowQueries queries, CancellationToken cancellationToken) =>
            Results.Ok(new WorkflowMyRequestsResponse(await queries.MineAsync(http.CommandContext(), cancellationToken))))
            .WithName("WorkflowListMyRequests")
            .Produces<WorkflowMyRequestsResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        read.MapGet("/requests/{id:guid}", async (HttpContext http, Guid id, WorkflowQueries queries, CancellationToken cancellationToken) =>
            Results.Ok(await queries.RequestAsync(http.CommandContext(), id, cancellationToken)))
            .WithName("WorkflowGetRequest")
            .Produces<RequestDetailView>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        read.MapGet("/exceptions", async (HttpContext http, bool? all, WorkflowQueries queries, CancellationToken cancellationToken) =>
            Results.Ok(new WorkflowExceptionsResponse(await queries.ExceptionsAsync(http.CommandContext(), all ?? false, cancellationToken))))
            .WithName("WorkflowListExceptions")
            .Produces<WorkflowExceptionsResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        read.MapGet("/preview", async (HttpContext http, string documentType, Guid unitId, string? amount, WorkflowQueries queries, CancellationToken cancellationToken) =>
            Results.Ok(await queries.PreviewAsync(http.CommandContext(), documentType, unitId, amount, cancellationToken)))
            .RequireEstrPermission(WorkflowPermissions.RequestsCreate)
            .WithName("WorkflowPreview")
            .Produces<PreviewView>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        read.MapGet("/general-requests/{id:guid}", async (HttpContext http, Guid id, WorkflowQueries queries, CancellationToken cancellationToken) =>
            Results.Ok(await queries.GeneralRequestAsync(http.CommandContext(), id, cancellationToken)))
            .WithName("WorkflowGetGeneralRequest")
            .Produces<GeneralRequestView>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        routes.MapPost("/v1/workflow/routes", async (HttpContext http, DefineRoute body, RouteCommands commands, CancellationToken cancellationToken) =>
            http.IdempotencyKey() is { } key
                ? http.Answer(await commands.DefineAsync(http.CommandContext(), body, key, cancellationToken))
                : EstrProblems.MissingIdempotencyKey())
            .RequireEstrPermission(WorkflowPermissions.RoutesManage)
            .WithName("WorkflowDefineRoute")
            .Produces<RouteDetailView>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        routes.MapPost("/v1/workflow/routes/{id:guid}/versions", async (HttpContext http, Guid id, ReviseRoute body, RouteCommands commands, CancellationToken cancellationToken) =>
            http.IdempotencyKey() is { } key
                ? http.Answer(await commands.ReviseAsync(http.CommandContext(), id, body, key, cancellationToken))
                : EstrProblems.MissingIdempotencyKey())
            .RequireEstrPermission(WorkflowPermissions.RoutesManage)
            .WithName("WorkflowReviseRoute")
            .Produces<RouteDetailView>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        routes.MapPost("/v1/workflow/requests/{id:guid}/decisions", async (HttpContext http, Guid id, Decide body, ApprovalEngine engine, CancellationToken cancellationToken) =>
            http.IdempotencyKey() is { } key
                ? http.Answer(await engine.DecideAsync(http.CommandContext(), id, body, key, cancellationToken))
                : EstrProblems.MissingIdempotencyKey())
            .RequireEstrPermission(WorkflowPermissions.TasksDecide)
            .WithName("WorkflowDecideRequest")
            .Produces<RequestDetailView>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        routes.MapPost("/v1/workflow/exceptions/{id:guid}/resolve", async (HttpContext http, Guid id, CloseItem body, ExceptionCommands commands, CancellationToken cancellationToken) =>
            http.IdempotencyKey() is { } key
                ? http.Answer(await commands.ResolveAsync(http.CommandContext(), id, body, key, cancellationToken))
                : EstrProblems.MissingIdempotencyKey())
            .RequireEstrPermission(WorkflowPermissions.RoutesManage)
            .WithName("WorkflowResolveException")
            .Produces<ExceptionView>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        routes.MapPost("/v1/workflow/general-requests", async (HttpContext http, NewGeneralRequest body, GeneralRequestCommands commands, CancellationToken cancellationToken) =>
            http.IdempotencyKey() is { } key
                ? http.Answer(await commands.CreateAsync(http.CommandContext(), body, key, cancellationToken))
                : EstrProblems.MissingIdempotencyKey())
            .RequireEstrPermission(WorkflowPermissions.RequestsCreate)
            .WithName("WorkflowCreateGeneralRequest")
            .Produces<GeneralRequestView>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        routes.MapPost("/v1/workflow/general-requests/{id:guid}/responses", async (HttpContext http, Guid id, Respond body, GeneralRequestCommands commands, CancellationToken cancellationToken) =>
            http.IdempotencyKey() is { } key
                ? http.Answer(await commands.RespondAsync(http.CommandContext(), id, body, key, cancellationToken))
                : EstrProblems.MissingIdempotencyKey())
            .RequireEstrPermission(WorkflowPermissions.RequestsCreate)
            .WithName("WorkflowRespondToGeneralRequest")
            .Produces<GeneralRequestView>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        routes.MapPost("/v1/workflow/general-requests/{id:guid}/withdraw", async (HttpContext http, Guid id, Withdraw body, GeneralRequestCommands commands, CancellationToken cancellationToken) =>
            http.IdempotencyKey() is { } key
                ? http.Answer(await commands.WithdrawAsync(http.CommandContext(), id, body, key, cancellationToken))
                : EstrProblems.MissingIdempotencyKey())
            .RequireEstrPermission(WorkflowPermissions.RequestsCreate)
            .WithName("WorkflowWithdrawGeneralRequest")
            .Produces<GeneralRequestView>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        return routes;
    }
}
