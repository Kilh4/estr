using Estr.Platform.Lists.Application;
using Estr.Platform.Lists.Contracts;
using Estr.Web;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Estr.Platform.Lists.Api;

public static class ListEndpoints
{
    /// <summary>
    /// Reading lists needs a signed-in user. Adding and changing items needs <c>lists.items.manage</c>, creating lists
    /// <c>lists.definitions.manage</c>, both over the company. Every write needs an Idempotency-Key.
    /// </summary>
    public static IEndpointRouteBuilder MapLists(this IEndpointRouteBuilder routes)
    {
        var read = routes.MapGroup("/v1/lists").RequireEstrUser();

        read.MapGet("", async (HttpContext http, ListQueries queries, CancellationToken cancellationToken) =>
            Results.Ok(new ListsResponse(await queries.ListsAsync(http.CommandContext(), cancellationToken))))
            .WithName("ListsListDefinitions")
            .Produces<ListsResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        read.MapGet("/{code}", async (HttpContext http, string code, DateOnly? on, bool? all, ListQueries queries, CancellationToken cancellationToken) =>
            Results.Ok(await queries.ListAsync(http.CommandContext(), code, on, all ?? false, cancellationToken)))
            .WithName("ListsGetList")
            .Produces<ChoiceListDetailView>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        read.MapGet("/{code}/items/{item}", async (HttpContext http, string code, string item, DateOnly? on, ListQueries queries, CancellationToken cancellationToken) =>
            Results.Ok(await queries.CheckAsync(http.CommandContext(), code, item, on, cancellationToken)))
            .WithName("ListsCheckItem")
            .Produces<ChoiceItemView>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        routes.MapPost("/v1/lists", async (HttpContext http, CreateChoiceList body, ListCommands commands, CancellationToken cancellationToken) =>
            http.IdempotencyKey() is { } key
                ? http.Answer(await commands.CreateListAsync(http.CommandContext(), body, key, cancellationToken))
                : EstrProblems.MissingIdempotencyKey())
            .RequireEstrPermission(ListsPermissions.DefinitionsManage)
            .WithName("ListsCreateList")
            .Produces<ChoiceListView>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        routes.MapPost("/v1/lists/{code}/items", async (HttpContext http, string code, AddChoiceItem body, ListCommands commands, CancellationToken cancellationToken) =>
            http.IdempotencyKey() is { } key
                ? http.Answer(await commands.AddItemAsync(http.CommandContext(), code, body, key, cancellationToken))
                : EstrProblems.MissingIdempotencyKey())
            .RequireEstrPermission(ListsPermissions.ItemsManage)
            .WithName("ListsAddItem")
            .Produces<ChoiceItemView>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        routes.MapPut("/v1/lists/{code}/items/{item}", async (HttpContext http, string code, string item, UpdateChoiceItem body, ListCommands commands, CancellationToken cancellationToken) =>
            http.IdempotencyKey() is { } key
                ? http.Answer(await commands.UpdateItemAsync(http.CommandContext(), code, item, body, key, cancellationToken))
                : EstrProblems.MissingIdempotencyKey())
            .RequireEstrPermission(ListsPermissions.ItemsManage)
            .WithName("ListsUpdateItem")
            .Produces<ChoiceItemView>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        return routes;
    }
}
