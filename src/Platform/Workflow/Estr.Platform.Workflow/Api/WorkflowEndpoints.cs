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
            .RequireEstrPermission(WorkflowPermissions.TasksDecide);

        read.MapGet("/routes", async (HttpContext http, WorkflowQueries queries, CancellationToken cancellationToken) =>
        {
            var (types, list) = await queries.RoutesAsync(http.CommandContext(), cancellationToken);
            return Results.Ok(new { documentTypes = types, routes = list });
        });

        read.MapGet("/routes/{id:guid}", async (HttpContext http, Guid id, WorkflowQueries queries, CancellationToken cancellationToken) =>
            Results.Ok(await queries.RouteAsync(http.CommandContext(), id, cancellationToken)));

        // Keyset pages of WorkflowQueries.InboxPageSize, oldest first; pass nextCursor back as ?cursor= for the next page.
        read.MapGet("/inbox", async (HttpContext http, string? cursor, WorkflowQueries queries, CancellationToken cancellationToken) =>
        {
            var page = await queries.InboxAsync(http.CommandContext(), cursor, cancellationToken);
            return Results.Ok(new { requests = page.Requests, nextCursor = page.NextCursor });
        });

        read.MapGet("/requests/mine", async (HttpContext http, WorkflowQueries queries, CancellationToken cancellationToken) =>
            Results.Ok(new { requests = await queries.MineAsync(http.CommandContext(), cancellationToken) }));

        read.MapGet("/requests/{id:guid}", async (HttpContext http, Guid id, WorkflowQueries queries, CancellationToken cancellationToken) =>
            Results.Ok(await queries.RequestAsync(http.CommandContext(), id, cancellationToken)));

        read.MapGet("/exceptions", async (HttpContext http, bool? all, WorkflowQueries queries, CancellationToken cancellationToken) =>
            Results.Ok(new { exceptions = await queries.ExceptionsAsync(http.CommandContext(), all ?? false, cancellationToken) }));

        read.MapGet("/preview", async (HttpContext http, string documentType, Guid unitId, string? amount, WorkflowQueries queries, CancellationToken cancellationToken) =>
            Results.Ok(await queries.PreviewAsync(http.CommandContext(), documentType, unitId, amount, cancellationToken)))
            .RequireEstrPermission(WorkflowPermissions.RequestsCreate);

        read.MapGet("/general-requests/{id:guid}", async (HttpContext http, Guid id, WorkflowQueries queries, CancellationToken cancellationToken) =>
            Results.Ok(await queries.GeneralRequestAsync(http.CommandContext(), id, cancellationToken)));

        routes.MapPost("/v1/workflow/routes", async (HttpContext http, DefineRoute body, RouteCommands commands, CancellationToken cancellationToken) =>
            http.IdempotencyKey() is { } key
                ? http.Answer(await commands.DefineAsync(http.CommandContext(), body, key, cancellationToken))
                : EstrProblems.MissingIdempotencyKey())
            .RequireEstrPermission(WorkflowPermissions.RoutesManage);

        routes.MapPost("/v1/workflow/routes/{id:guid}/versions", async (HttpContext http, Guid id, ReviseRoute body, RouteCommands commands, CancellationToken cancellationToken) =>
            http.IdempotencyKey() is { } key
                ? http.Answer(await commands.ReviseAsync(http.CommandContext(), id, body, key, cancellationToken))
                : EstrProblems.MissingIdempotencyKey())
            .RequireEstrPermission(WorkflowPermissions.RoutesManage);

        routes.MapPost("/v1/workflow/requests/{id:guid}/decisions", async (HttpContext http, Guid id, Decide body, ApprovalEngine engine, CancellationToken cancellationToken) =>
            http.IdempotencyKey() is { } key
                ? http.Answer(await engine.DecideAsync(http.CommandContext(), id, body, key, cancellationToken))
                : EstrProblems.MissingIdempotencyKey())
            .RequireEstrPermission(WorkflowPermissions.TasksDecide);

        routes.MapPost("/v1/workflow/exceptions/{id:guid}/resolve", async (HttpContext http, Guid id, CloseItem body, ExceptionCommands commands, CancellationToken cancellationToken) =>
            http.IdempotencyKey() is { } key
                ? http.Answer(await commands.ResolveAsync(http.CommandContext(), id, body, key, cancellationToken))
                : EstrProblems.MissingIdempotencyKey())
            .RequireEstrPermission(WorkflowPermissions.RoutesManage);

        routes.MapPost("/v1/workflow/general-requests", async (HttpContext http, NewGeneralRequest body, GeneralRequestCommands commands, CancellationToken cancellationToken) =>
            http.IdempotencyKey() is { } key
                ? http.Answer(await commands.CreateAsync(http.CommandContext(), body, key, cancellationToken))
                : EstrProblems.MissingIdempotencyKey())
            .RequireEstrPermission(WorkflowPermissions.RequestsCreate);

        routes.MapPost("/v1/workflow/general-requests/{id:guid}/responses", async (HttpContext http, Guid id, Respond body, GeneralRequestCommands commands, CancellationToken cancellationToken) =>
            http.IdempotencyKey() is { } key
                ? http.Answer(await commands.RespondAsync(http.CommandContext(), id, body, key, cancellationToken))
                : EstrProblems.MissingIdempotencyKey())
            .RequireEstrPermission(WorkflowPermissions.RequestsCreate);

        routes.MapPost("/v1/workflow/general-requests/{id:guid}/withdraw", async (HttpContext http, Guid id, Withdraw body, GeneralRequestCommands commands, CancellationToken cancellationToken) =>
            http.IdempotencyKey() is { } key
                ? http.Answer(await commands.WithdrawAsync(http.CommandContext(), id, body, key, cancellationToken))
                : EstrProblems.MissingIdempotencyKey())
            .RequireEstrPermission(WorkflowPermissions.RequestsCreate);

        return routes;
    }
}
