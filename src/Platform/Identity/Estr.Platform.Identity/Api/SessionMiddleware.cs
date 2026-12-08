using Estr.Platform.Identity.Application;
using Estr.Web;
using Microsoft.AspNetCore.Http;

namespace Estr.Platform.Identity.Api;

/// <summary>
/// Marks the one endpoint that issues a new CSRF token for the cookie's own session (SEC-1), so it is the one unsafe request a cookie
/// session may send without the token. Safe because the cookie is SameSite=Strict (no other site can make the browser send it) and
/// the API allows no cross-origin reads, so the new token reaches only a page of this origin.
/// </summary>
public sealed record CsrfRenewalEndpoint;

/// <summary>
/// Resolves the session of the request. Browsers send the HttpOnly cookie and, on unsafe methods, the CSRF token header;
/// desktop and mobile send "Authorization: Bearer". A session from another tenant is simply not found in this tenant's schema.
/// </summary>
public sealed class SessionMiddleware(RequestDelegate next)
{
    public const string CookieName = "estr_session";
    public const string CsrfHeader = "X-CSRF-Token";

    public async Task InvokeAsync(HttpContext http, SessionAuthenticator authenticator)
    {
        if (http.Request.Path.StartsWithSegments("/health", StringComparison.OrdinalIgnoreCase))
        {
            await next(http);
            return;
        }

        var (token, fromCookie) = ReadToken(http.Request);
        if (token is null)
        {
            await next(http);
            return;
        }

        var tenant = TenantResolutionMiddleware.Tenant(http);
        var check = await authenticator.AuthenticateAsync(tenant.Id, token, fromCookie ? SessionKinds.Browser : SessionKinds.Device, http.TraceIdentifier, http.RequestAborted);
        switch (check)
        {
            case SessionCheck.Valid valid:
                if (fromCookie && !HttpMethods.IsGet(http.Request.Method) && !HttpMethods.IsHead(http.Request.Method) && !HttpMethods.IsOptions(http.Request.Method)
                    && http.GetEndpoint()?.Metadata.GetMetadata<CsrfRenewalEndpoint>() is null)
                {
                    var csrf = http.Request.Headers[CsrfHeader].ToString();
                    if (string.IsNullOrEmpty(csrf) || !Tokens.Matches(csrf, valid.Session.CsrfHash))
                    {
                        await EstrProblems.Problem(StatusCodes.Status403Forbidden, "identity.csrf", "انتهت صلاحية الصفحة أو أُرسل الطلب من خارجها. حدّث الصفحة وأعد المحاولة.").ExecuteAsync(http);
                        return;
                    }
                }

                EstrUserAccessor.Set(http, new EstrUser(valid.Session.UserId, valid.Session.Username, valid.Session.DisplayName, valid.Session.Id, tenant.Id));
                break;
            case SessionCheck.Expired expired:
                EstrUserAccessor.SetProblem(http, "session." + expired.Reason);
                break;
            default:
                EstrUserAccessor.SetProblem(http, "session.unknown");
                break;
        }

        await next(http);
    }

    private static (string? Token, bool FromCookie) ReadToken(HttpRequest request)
    {
        var auth = request.Headers.Authorization.ToString();
        if (auth.StartsWith("Bearer ", StringComparison.Ordinal) && auth[7..].Trim() is { Length: > 0 } bearer)
        {
            return (bearer, false);
        }

        return request.Cookies.TryGetValue(CookieName, out var cookie) && !string.IsNullOrEmpty(cookie) ? (cookie, true) : (null, false);
    }
}
