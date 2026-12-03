using System.Text;
using System.Text.Json;
using Estr.Platform.Diagnostics.Application;
using Estr.Web;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Estr.Platform.Diagnostics.Api;

public static class DiagnosticsEndpoints
{
    public static IEndpointRouteBuilder MapDiagnostics(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/v1/screens/diagnostics.ping", () => Results.Json(PingScreen.Definition))
            .RequireEstrUser()
            .WithName("DiagnosticsGetPingScreen")
            .Produces<JsonElement>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        var group = routes.MapGroup("/v1/diagnostics").RequireEstrUser();

        group.MapPost("/pings", async (HttpContext http, CreatePing body, CreatePingHandler handler, CancellationToken cancellationToken) =>
        {
            var key = http.Request.Headers["Idempotency-Key"].ToString();
            if (string.IsNullOrWhiteSpace(key))
            {
                return EstrProblems.MissingIdempotencyKey();
            }

            var outcome = await handler.HandleAsync(http.CommandContext(), body, key, cancellationToken);
            if (outcome.Replayed)
            {
                http.Response.Headers["Idempotent-Replayed"] = "true";
            }

            return Results.Content(outcome.Response.Body, "application/json", Encoding.UTF8, outcome.Response.StatusCode);
        })
            .WithName("DiagnosticsCreatePing")
            .Produces<PingView>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapGet("/pings/{id:guid}", async (HttpContext http, Guid id, GetPingHandler handler, CancellationToken cancellationToken) =>
        {
            var view = await handler.HandleAsync(http.CommandContext(), id, cancellationToken);
            return view is null
                ? EstrProblems.NotFound("diagnostics.ping.not_found", "لا توجد إشارة بهذا المعرّف في منشأتك. تأكد من المعرّف.")
                : Results.Ok(view);
        })
            .WithName("DiagnosticsGetPing")
            .Produces<PingView>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        return routes;
    }
}
