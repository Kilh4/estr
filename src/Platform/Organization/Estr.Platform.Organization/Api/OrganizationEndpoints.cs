using Estr.Platform.Organization.Application;
using Estr.Platform.Organization.Contracts;
using Estr.Web;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Estr.Platform.Organization.Api;

public static class OrganizationEndpoints
{

    /// <summary>
    /// Reading the structure needs a signed-in user (people pick their project from it). Changing it needs the permission
    /// over the units concerned: the endpoint checks it is held somewhere, the handler checks the exact units.
    /// Every write needs an Idempotency-Key.
    /// </summary>
    public static IEndpointRouteBuilder MapOrganization(this IEndpointRouteBuilder routes)
    {
        var read = routes.MapGroup("/v1/organization").RequireEstrUser();
        var structure = routes.MapGroup("/v1/organization").RequireEstrPermission(OrganizationPermissions.StructureManage);

        read.MapGet("/tree", async (HttpContext http, OrganizationQueries queries, CancellationToken cancellationToken) =>
            Results.Ok(await queries.TreeAsync(http.CommandContext(), cancellationToken)))
            .WithName("OrganizationGetTree")
            .Produces<OrgTreeView>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        read.MapGet("/legal-entities", async (HttpContext http, OrganizationQueries queries, CancellationToken cancellationToken) =>
            Results.Ok(new OrganizationLegalEntitiesResponse(await queries.LegalEntitiesAsync(http.CommandContext(), cancellationToken))))
            .WithName("OrganizationListLegalEntities")
            .Produces<OrganizationLegalEntitiesResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        read.MapGet("/functions", async (HttpContext http, OrganizationQueries queries, CancellationToken cancellationToken) =>
            Results.Ok(new OrganizationFunctionsResponse(await queries.FunctionsAsync(http.CommandContext(), cancellationToken))))
            .WithName("OrganizationListFunctions")
            .Produces<OrganizationFunctionsResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        routes.MapPost("/v1/organization/legal-entities", async (HttpContext http, CreateLegalEntity body, OrganizationCommands commands, CancellationToken cancellationToken) =>
            http.IdempotencyKey() is { } key
                ? http.Answer(await commands.CreateLegalEntityAsync(http.CommandContext(), body, key, cancellationToken))
                : EstrProblems.MissingIdempotencyKey())
            .RequireEstrPermission(OrganizationPermissions.LegalEntityManage)
            .WithName("OrganizationCreateLegalEntity")
            .Produces<LegalEntityView>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        structure.MapPost("/units", async (HttpContext http, CreateOrgUnit body, OrganizationCommands commands, CancellationToken cancellationToken) =>
            http.IdempotencyKey() is { } key
                ? http.Answer(await commands.CreateUnitAsync(http.CommandContext(), body, key, cancellationToken))
                : EstrProblems.MissingIdempotencyKey())
            .WithName("OrganizationCreateUnit")
            .Produces<OrgUnitView>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        structure.MapPost("/units/{id:guid}/move", async (HttpContext http, Guid id, MoveOrgUnit body, OrganizationCommands commands, CancellationToken cancellationToken) =>
            http.IdempotencyKey() is { } key
                ? http.Answer(await commands.MoveUnitAsync(http.CommandContext(), id, body, key, cancellationToken))
                : EstrProblems.MissingIdempotencyKey())
            .WithName("OrganizationMoveUnit")
            .Produces<OrgUnitView>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        structure.MapPost("/units/{id:guid}/close", async (HttpContext http, Guid id, OrganizationCommands commands, CancellationToken cancellationToken) =>
            http.IdempotencyKey() is { } key
                ? http.Answer(await commands.CloseUnitAsync(http.CommandContext(), id, key, cancellationToken))
                : EstrProblems.MissingIdempotencyKey())
            .WithName("OrganizationCloseUnit")
            .Produces<OrgUnitView>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        structure.MapPut("/units/{id:guid}/legal-entity", async (HttpContext http, Guid id, SetUnitLegalEntity body, OrganizationCommands commands, CancellationToken cancellationToken) =>
            http.IdempotencyKey() is { } key
                ? http.Answer(await commands.SetLegalEntityAsync(http.CommandContext(), id, body, key, cancellationToken))
                : EstrProblems.MissingIdempotencyKey())
            .WithName("OrganizationSetUnitLegalEntity")
            .Produces<OrgUnitView>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        return routes;
    }
}
