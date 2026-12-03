using Estr.Platform.Audit.Application;
using Estr.Platform.Audit.Contracts;
using Estr.Platform.Audit.Infrastructure;
using Estr.Web;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Estr.Platform.Audit.Api;

public static class AuditEndpoints
{
    public static IEndpointRouteBuilder MapAudit(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/v1/audit/mine", async (HttpContext http, int? days, AuditQueries queries, CancellationToken cancellationToken) =>
            Results.Ok(await queries.MineAsync(http.CommandContext(), days ?? 7, cancellationToken)))
            .RequireEstrUser()
            .WithName("AuditGetMine")
            .Produces<MineView>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        routes.MapGet("/v1/audit/lines", async (
            HttpContext http, string? entity, string? entityId, string? actor, string? action, DateTimeOffset? from, DateTimeOffset? to, long? beforeSeq, int? limit,
            AuditQueries queries, CancellationToken cancellationToken) =>
            Results.Ok(await queries.LinesAsync(http.CommandContext(), new LineFilter(entity, entityId, actor, action, from, to, beforeSeq, limit ?? 50), cancellationToken)))
            .RequireEstrPermission(AuditPermissions.LogView)
            .WithName("AuditListLines")
            .Produces<LinesView>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        // A check reads and records its result; repeating it is safe (each run is its own record), so it takes no Idempotency-Key.
        routes.MapPost("/v1/audit/integrity/checks", async (HttpContext http, AuditIntegrity integrity, CancellationToken cancellationToken) =>
            Results.Ok(await integrity.CheckAsync(http.CommandContext(), cancellationToken)))
            .RequireEstrPermission(AuditPermissions.IntegrityVerify)
            .WithName("AuditRunIntegrityCheck")
            .Produces<IntegrityReport>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        routes.MapGet("/v1/audit/integrity/checks", async (HttpContext http, int? limit, AuditIntegrity integrity, CancellationToken cancellationToken) =>
            Results.Ok(new AuditIntegrityRunsResponse(await integrity.RunsAsync(http.CommandContext(), limit ?? 20, cancellationToken))))
            .RequireEstrPermission(AuditPermissions.IntegrityVerify)
            .WithName("AuditListIntegrityChecks")
            .Produces<AuditIntegrityRunsResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        return routes;
    }
}
