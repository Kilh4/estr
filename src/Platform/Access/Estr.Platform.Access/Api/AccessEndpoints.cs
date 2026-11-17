using Estr.Platform.Access.Application;
using Estr.Platform.Access.Contracts;
using Estr.Web;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Estr.Platform.Access.Api;

public static class AccessEndpoints
{
    public static IEndpointRouteBuilder MapAccess(this IEndpointRouteBuilder routes)
    {
        var read = routes.MapGroup("/v1/access").RequireEstrUser();

        read.MapGet("/permissions", async (HttpContext http, AccessQueries queries, CancellationToken cancellationToken) =>
            Results.Ok(new { permissions = await queries.PermissionsAsync(http.CommandContext(), cancellationToken) }));

        read.MapGet("/roles", async (HttpContext http, AccessQueries queries, CancellationToken cancellationToken) =>
            Results.Ok(new { roles = await queries.RolesAsync(http.CommandContext(), cancellationToken) }));

        read.MapGet("/me", async (HttpContext http, AccessQueries queries, CancellationToken cancellationToken) =>
            Results.Ok(await queries.MineAsync(http.CommandContext(), cancellationToken)));

        routes.MapGet("/v1/access/units/{id:guid}/assignments", async (HttpContext http, Guid id, bool? history, AccessQueries queries, CancellationToken cancellationToken) =>
            Results.Ok(new { assignments = await queries.AssignmentsUnderAsync(http.CommandContext(), id, history ?? false, cancellationToken) }))
            .RequireEstrPermission(Permissions.GrantsView);

        routes.MapPost("/v1/access/assignments", async (HttpContext http, GrantRole body, AccessCommands commands, CancellationToken cancellationToken) =>
            http.IdempotencyKey() is { } key
                ? http.Answer(await commands.GrantAsync(http.CommandContext(), body, key, cancellationToken))
                : EstrProblems.MissingIdempotencyKey())
            .RequireEstrPermission(Permissions.GrantsManage);

        routes.MapPost("/v1/access/assignments/{id:guid}/revoke", async (HttpContext http, Guid id, AccessCommands commands, CancellationToken cancellationToken) =>
            http.IdempotencyKey() is { } key
                ? http.Answer(await commands.RevokeAsync(http.CommandContext(), id, key, cancellationToken))
                : EstrProblems.MissingIdempotencyKey())
            .RequireEstrPermission(Permissions.GrantsManage);

        routes.MapPost("/v1/access/roles", async (HttpContext http, CreateRole body, AccessCommands commands, CancellationToken cancellationToken) =>
            http.IdempotencyKey() is { } key
                ? http.Answer(await commands.CreateRoleAsync(http.CommandContext(), body, key, cancellationToken))
                : EstrProblems.MissingIdempotencyKey())
            .RequireEstrPermission(Permissions.RolesManage);

        return routes;
    }
}
