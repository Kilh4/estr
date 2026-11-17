using Estr.Application;
using Estr.Kernel;
using Estr.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Estr.Web;

public sealed record HttpCommandContext(TenantId Tenant, string Actor, string? OnBehalfOf, string CorrelationId) : ICommandContext;

/// <summary>Resolves the tenant from the request host (target-architecture §5). Unknown host answers 404 and nothing else runs.</summary>
public sealed class TenantResolutionMiddleware(RequestDelegate next)
{
    private const string Key = "estr.tenant";

    public async Task InvokeAsync(HttpContext http, TenantDirectory tenants)
    {
        if (http.Request.Path.StartsWithSegments("/health", StringComparison.OrdinalIgnoreCase))
        {
            await next(http);
            return;
        }

        var tenant = await tenants.FindByHostAsync(http.Request.Host.Host, http.RequestAborted);
        if (tenant is null)
        {
            await EstrProblems.NotFound("tenant.unknown_host", "لا توجد منشأة مسجلة بهذا العنوان. تأكد من عنوان الخادم الذي أعطاك إياه مسؤول النظام.").ExecuteAsync(http);
            return;
        }

        http.Items[Key] = tenant;
        await next(http);
    }

    public static TenantInfo Tenant(HttpContext http) =>
        http.Items.TryGetValue(Key, out var value) && value is TenantInfo t
            ? t
            : throw new InvalidOperationException("No tenant resolved for this request (constitution 9).");
}

public static class WebExtensions
{
    /// <summary>
    /// The acting identity. Until identity and sessions arrive (delivery plan slice 8) the walking skeleton records the
    /// fixed actor "anonymous:walking-skeleton"; no command other than diagnostics is exposed before that.
    /// </summary>
    public static ICommandContext CommandContext(this HttpContext http) =>
        new HttpCommandContext(TenantResolutionMiddleware.Tenant(http).Id, "anonymous:walking-skeleton", null, http.TraceIdentifier);

    public static IApplicationBuilder UseEstrTenancy(this IApplicationBuilder app) => app.UseMiddleware<TenantResolutionMiddleware>();

    /// <summary>Business refusals become 422 with their code; nothing else leaks internals.</summary>
    public static IApplicationBuilder UseEstrErrors(this IApplicationBuilder app) =>
        app.Use(async (http, next) =>
        {
            try
            {
                await next(http);
            }
            catch (DomainException ex) when (!http.Response.HasStarted)
            {
                await EstrProblems.Problem(StatusCodes.Status422UnprocessableEntity, ex.Code, ex.Message).ExecuteAsync(http);
            }
        });

    public static IServiceCollection AddEstrWeb(this IServiceCollection services)
    {
        services.AddProblemDetails();
        return services;
    }
}
