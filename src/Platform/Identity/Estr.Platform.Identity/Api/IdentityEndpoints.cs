using Estr.Platform.Identity.Application;
using Estr.Web;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Hosting;

namespace Estr.Platform.Identity.Api;

public static class IdentityEndpoints
{
    public static IEndpointRouteBuilder MapIdentity(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/v1/identity");

        // Sign-in. Not idempotency-keyed: the body carries a password, and a repeated sign-in simply opens another session.
        group.MapPost("/sessions", async (HttpContext http, LoginRequest body, LoginHandler handler, IHostEnvironment environment, CancellationToken cancellationToken) =>
        {
            var tenant = TenantResolutionMiddleware.Tenant(http);
            // A browser session the cookie carried (the middleware has already checked its CSRF token) is replaced by this sign-in (TD-057).
            var replacing = EstrUserAccessor.Get(http) is { } current && !http.Request.Headers.Authorization.ToString().StartsWith("Bearer ", StringComparison.Ordinal)
                ? new ReplacedSession(current.UserId, current.SessionId)
                : null;
            var outcome = await handler.HandleAsync(tenant.Id, body, http.Connection.RemoteIpAddress?.ToString(), http.Request.Headers.UserAgent.ToString(), http.TraceIdentifier, cancellationToken, replacing);
            switch (outcome)
            {
                case LoginOutcome.Success { Session: var s }:
                    if (s.Kind == SessionKinds.Browser)
                    {
                        http.Response.Cookies.Append(SessionMiddleware.CookieName, s.Token, SessionCookie(http, environment));
                    }

                    return Results.Ok(new IdentitySignInResponse(
                        new IdentityUserResponse(s.UserId, s.Username, s.DisplayName),
                        s.SessionId,
                        s.CsrfToken,
                        s.Kind == SessionKinds.Device ? s.Token : null,
                        s.IdleMinutes,
                        s.AbsoluteExpiresAt));
                case LoginOutcome.Locked locked:
                    return EstrProblems.Problem(StatusCodes.Status423Locked, "identity.locked",
                        $"الحساب مقفل مؤقتًا بسبب محاولات دخول فاشلة. حاول بعد {locked.Minutes} دقيقة أو اطلب من مدير النظام فتحه.",
                        new Dictionary<string, object?> { ["minutes"] = locked.Minutes });
                default:
                    return EstrProblems.Problem(StatusCodes.Status401Unauthorized, "identity.invalid_credentials", "اسم المستخدم أو كلمة المرور غير صحيحة.");
            }
        })
            .AllowAnonymousEstr()
            .WithName("IdentitySignIn")
            .Produces<IdentitySignInResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status423Locked);

        group.MapDelete("/sessions/current", async (HttpContext http, SessionsHandler handler, IHostEnvironment environment, CancellationToken cancellationToken) =>
        {
            var user = EstrUserAccessor.Get(http)!;
            await handler.LogoutAsync(http.CommandContext(), user.UserId, user.SessionId, cancellationToken);
            http.Response.Cookies.Delete(SessionMiddleware.CookieName, SessionCookie(http, environment));
            return Results.NoContent();
        })
            .RequireEstrUser()
            .WithName("IdentitySignOut")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("/me", (HttpContext http) =>
        {
            var user = EstrUserAccessor.Get(http)!;
            return Results.Ok(new IdentityMeResponse(user.UserId, user.Username, user.DisplayName, user.SessionId));
        })
            .RequireEstrUser()
            .WithName("IdentityGetMe")
            .Produces<IdentityMeResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("/sessions", async (HttpContext http, SessionsHandler handler, CancellationToken cancellationToken) =>
        {
            var user = EstrUserAccessor.Get(http)!;
            return Results.Ok(new IdentitySessionsResponse(await handler.ListAsync(http.CommandContext(), user.UserId, user.SessionId, cancellationToken)));
        })
            .RequireEstrUser()
            .WithName("IdentityListSessions")
            .Produces<IdentitySessionsResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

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
        })
            .RequireEstrUser()
            .WithName("IdentityRevokeSession")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        // SEC-1: a tab opened on its own has the shared cookie but no CSRF token (tokens live in each tab's sessionStorage). It asks for a
        // new one here. No Idempotency-Key, like sign-in: repeating it only issues another token.
        group.MapPost("/sessions/current/csrf", async (HttpContext http, SessionsHandler handler, CancellationToken cancellationToken) =>
        {
            var user = EstrUserAccessor.Get(http)!;
            var token = await handler.RenewCsrfAsync(http.CommandContext(), user.UserId, user.SessionId, cancellationToken);
            return Results.Ok(new IdentityCsrfResponse(user.SessionId, token));
        })
            .RequireEstrUser()
            .WithMetadata(new CsrfRenewalEndpoint())
            .WithName("IdentityRenewCsrf")
            .Produces<IdentityCsrfResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapPost("/sessions:sign-out-others", async (HttpContext http, SessionsHandler handler, CancellationToken cancellationToken) =>
        {
            var user = EstrUserAccessor.Get(http)!;
            return Results.Ok(new IdentitySignOutOthersResponse(await handler.SignOutOthersAsync(http.CommandContext(), user.UserId, user.SessionId, cancellationToken)));
        })
            .RequireEstrUser()
            .WithName("IdentitySignOutOthers")
            .Produces<IdentitySignOutOthersResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/password", async (HttpContext http, ChangePassword body, ChangePasswordHandler handler, CancellationToken cancellationToken) =>
        {
            var user = EstrUserAccessor.Get(http)!;
            await handler.HandleAsync(http.CommandContext(), user.UserId, user.SessionId, body, cancellationToken);
            return Results.NoContent();
        })
            .RequireEstrUser()
            .WithName("IdentityChangePassword")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        return routes;
    }

    /// <summary>
    /// The browser session cookie's attributes, the same when it is set and when it is deleted (a browser matches a deletion by name,
    /// path and domain; the rest keeps the deleting Set-Cookie as strict as the original). Secure everywhere except Development, where
    /// plain HTTP keeps it off (SEC-2).
    /// </summary>
    private static CookieOptions SessionCookie(HttpContext http, IHostEnvironment environment) => new()
    {
        HttpOnly = true,
        SameSite = SameSiteMode.Strict,
        Secure = !environment.IsDevelopment() || http.Request.IsHttps,
        Path = "/",
        IsEssential = true,
    };
}
