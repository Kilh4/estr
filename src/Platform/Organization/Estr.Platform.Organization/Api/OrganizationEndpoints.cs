using Estr.Platform.Organization.Application;
using Estr.Web;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Estr.Platform.Organization.Api;

public static class OrganizationEndpoints
{
    /// <summary>
    /// Reading the structure needs a signed-in user; changing it needs a system administrator until slice 10 replaces this
    /// with permissions on the unit. Every write needs an Idempotency-Key.
    /// </summary>
    public static IEndpointRouteBuilder MapOrganization(this IEndpointRouteBuilder routes)
    {
        var read = routes.MapGroup("/v1/organization").RequireEstrUser();
        var write = routes.MapGroup("/v1/organization").RequireEstrSystemAdmin();

        read.MapGet("/tree", async (HttpContext http, OrganizationQueries queries, CancellationToken cancellationToken) =>
            Results.Ok(await queries.TreeAsync(http.CommandContext(), cancellationToken)));

        read.MapGet("/legal-entities", async (HttpContext http, OrganizationQueries queries, CancellationToken cancellationToken) =>
            Results.Ok(new { legalEntities = await queries.LegalEntitiesAsync(http.CommandContext(), cancellationToken) }));

        read.MapGet("/functions", async (HttpContext http, OrganizationQueries queries, CancellationToken cancellationToken) =>
            Results.Ok(new { functions = await queries.FunctionsAsync(http.CommandContext(), cancellationToken) }));

        write.MapPost("/legal-entities", async (HttpContext http, CreateLegalEntity body, OrganizationCommands commands, CancellationToken cancellationToken) =>
            http.IdempotencyKey() is { } key
                ? http.Answer(await commands.CreateLegalEntityAsync(http.CommandContext(), body, key, cancellationToken))
                : EstrProblems.MissingIdempotencyKey());

        write.MapPost("/units", async (HttpContext http, CreateOrgUnit body, OrganizationCommands commands, CancellationToken cancellationToken) =>
            http.IdempotencyKey() is { } key
                ? http.Answer(await commands.CreateUnitAsync(http.CommandContext(), body, key, cancellationToken))
                : EstrProblems.MissingIdempotencyKey());

        write.MapPost("/units/{id:guid}/move", async (HttpContext http, Guid id, MoveOrgUnit body, OrganizationCommands commands, CancellationToken cancellationToken) =>
            http.IdempotencyKey() is { } key
                ? http.Answer(await commands.MoveUnitAsync(http.CommandContext(), id, body, key, cancellationToken))
                : EstrProblems.MissingIdempotencyKey());

        write.MapPost("/units/{id:guid}/close", async (HttpContext http, Guid id, OrganizationCommands commands, CancellationToken cancellationToken) =>
            http.IdempotencyKey() is { } key
                ? http.Answer(await commands.CloseUnitAsync(http.CommandContext(), id, key, cancellationToken))
                : EstrProblems.MissingIdempotencyKey());

        write.MapPut("/units/{id:guid}/legal-entity", async (HttpContext http, Guid id, SetUnitLegalEntity body, OrganizationCommands commands, CancellationToken cancellationToken) =>
            http.IdempotencyKey() is { } key
                ? http.Answer(await commands.SetLegalEntityAsync(http.CommandContext(), id, body, key, cancellationToken))
                : EstrProblems.MissingIdempotencyKey());

        return routes;
    }
}
