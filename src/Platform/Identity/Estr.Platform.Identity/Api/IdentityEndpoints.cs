using Estr.Platform.Identity.Application;
using Estr.Web;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Estr.Platform.Identity.Api;

public static class IdentityEndpoints
{
    public static IEndpointRouteBuilder MapIdentity(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/v1/identity");

        // Sign-in. Not idempotency-keyed: the body carries a password, and a repeated sign-in simply opens another session.
        group.MapPost("/sessions", async (HttpContext http, LoginRequest body, LoginHandler handler, CancellationToken cancellationToken) =>
        {
            var tenant = TenantResolutionMiddleware.Tenant(http);
            var outcome = await handler.HandleAsync(tenant.Id, body, http.Connection.RemoteIpAddress?.ToString(), http.Request.Headers.UserAgent.ToString(), http.TraceIdentifier, cancellationToken);
            switch (outcome)
            {
                case LoginOutcome.Success { Session: var s }:
                    if (s.Kind == "browser")
                    {
                        http.Response.Cookies.Append(SessionMiddleware.CookieName, s.Token, new CookieOptions
                        {
                            HttpOnly = true,
                            SameSite = SameSiteMode.Strict,
                            Secure = http.Request.IsHttps,
                            Path = "/",
                            IsEssential = true,
                        });
                    }

                    return Results.Ok(new
                    {
                        user = new { id = s.UserId, username = s.Username, displayName = s.DisplayName },
                        sessionId = s.SessionId,
                        csrfToken = s.CsrfToken,
                        deviceToken = s.Kind == "device" ? s.Token : null,
                        idleMinutes = s.IdleMinutes,
                        absoluteExpiresAt = s.AbsoluteExpiresAt,
                    });
                case LoginOutcome.Locked locked:
                    return EstrProblems.Problem(StatusCodes.Status423Locked, "identity.locked",
                        $"الحساب مقفل مؤقتًا بسبب محاولات دخول فاشلة. حاول بعد {locked.Minutes} دقيقة أو اطلب من مدير النظام فتحه.",
                        new Dictionary<string, object?> { ["minutes"] = locked.Minutes });
                default:
                    return EstrProblems.Problem(StatusCodes.Status401Unauthorized, "identity.invalid_credentials", "اسم المستخدم أو كلمة المرور غير صحيحة.");
            }
        }).AllowAnonymousEstr();

        group.MapDelete("/sessions/current", async (HttpContext http, SessionsHandler handler, CancellationToken cancellationToken) =>
        {
            var user = EstrUserAccessor.Get(http)!;
            await handler.LogoutAsync(http.CommandContext(), user.UserId, user.SessionId, cancellationToken);
            http.Response.Cookies.Delete(SessionMiddleware.CookieName, new CookieOptions { Path = "/" });
            return Results.NoContent();
        }).RequireEstrUser();

        group.MapGet("/me", (HttpContext http) =>
        {
            var user = EstrUserAccessor.Get(http)!;
            return Results.Ok(new { id = user.UserId, username = user.Username, displayName = user.DisplayName, sessionId = user.SessionId, isSystemAdmin = user.IsSystemAdmin });
        }).RequireEstrUser();

        group.MapGet("/sessions", async (HttpContext http, SessionsHandler handler, CancellationToken cancellationToken) =>
        {
            var user = EstrUserAccessor.Get(http)!;
            return Results.Ok(new { sessions = await handler.ListAsync(http.CommandContext(), user.UserId, user.SessionId, cancellationToken) });
        }).RequireEstrUser();

        group.MapDelete("/sessions/{id:guid}", async (HttpContext http, Guid id, SessionsHandler handler, CancellationToken cancellationToken) =>
        {
            var user = EstrUserAccessor.Get(http)!;
            try
            {
                await handler.SignOutAsync(http.CommandContext(), user.UserId, user.SessionId, id, cancellationToken);
                return Results.NoContent();
            }
            catch (SessionNotFoundException ex)
            {
                return EstrProblems.NotFound("identity.session_not_found", ex.Message);
            }
        }).RequireEstrUser();

        group.MapPost("/sessions:sign-out-others", async (HttpContext http, SessionsHandler handler, CancellationToken cancellationToken) =>
        {
            var user = EstrUserAccessor.Get(http)!;
            return Results.Ok(new { signedOut = await handler.SignOutOthersAsync(http.CommandContext(), user.UserId, user.SessionId, cancellationToken) });
        }).RequireEstrUser();

        group.MapPost("/password", async (HttpContext http, ChangePassword body, ChangePasswordHandler handler, CancellationToken cancellationToken) =>
        {
            var user = EstrUserAccessor.Get(http)!;
            await handler.HandleAsync(http.CommandContext(), user.UserId, user.SessionId, body, cancellationToken);
            return Results.NoContent();
        }).RequireEstrUser();

        return routes;
    }
}
