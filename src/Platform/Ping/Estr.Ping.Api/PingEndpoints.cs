using Estr.Application;
using Estr.Kernel;
using Estr.Ping.Application;
using Estr.Ping.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Estr.Ping.Api;

/// <summary>HTTP surface of the Ping module. Tenant and actor come from the platform pipeline, never from the body.</summary>
public static class PingEndpoints
{
    public static IEndpointRouteBuilder MapPing(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        routes.MapPost("/api/ping", CreateAsync);
        return routes;
    }

    private static async Task<IResult> CreateAsync(HttpContext http, CreatePingRequest request, CreatePingHandler handler, CancellationToken cancellationToken)
    {
        if (!http.Request.Headers.TryGetValue("Idempotency-Key", out var key) || string.IsNullOrWhiteSpace(key))
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "أرسل ترويسة Idempotency-Key مع الطلب.");
        }

        if (http.Items["estr.context"] is not Func<IdempotencyKey, CommandContext> contextFactory)
        {
            return Results.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "سجّل الدخول ثم أعد المحاولة.");
        }

        if (key.ToString().Length > IdempotencyKey.MaxLength)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: $"ترويسة Idempotency-Key أطول من {IdempotencyKey.MaxLength} حرفًا. أرسل مفتاحًا أقصر.",
                extensions: new Dictionary<string, object?> { ["code"] = "idempotency.key_too_long" });
        }

        try
        {
            var result = await handler.HandleAsync(contextFactory(new IdempotencyKey(key.ToString())), request, cancellationToken).ConfigureAwait(false);
            return Results.Created($"/api/ping/{result.Id}", result);
        }
        catch (IdempotencyConflictException ex)
        {
            return Results.Problem(statusCode: StatusCodes.Status409Conflict, title: ex.Message, extensions: new Dictionary<string, object?> { ["code"] = "idempotency.conflict" });
        }
        catch (KernelRuleException ex)
        {
            return Results.Problem(statusCode: StatusCodes.Status422UnprocessableEntity, title: ex.Message, extensions: new Dictionary<string, object?> { ["code"] = ex.Code });
        }
    }
}
