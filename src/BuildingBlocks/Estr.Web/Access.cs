using Estr.Application;
using Estr.Kernel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Estr.Web;

/// <summary>The signed-in user of this request, set by the Identity module's session middleware.</summary>
public sealed record EstrUser(Guid UserId, string Username, string DisplayName, Guid SessionId, TenantId Tenant)
{
    /// <summary>The audit actor: a stable id, never a display name.</summary>
    public string Actor => "user:" + UserId.ToString("D");
}

public enum EstrAccess
{
    Anonymous,

    /// <summary>Any signed-in user: reading shared data, or acting on the user's own account and sessions.</summary>
    Authenticated,

    /// <summary>A signed-in user who holds the permission over at least one unit. The handler then checks the exact unit.</summary>
    Permission,
}

/// <summary>Every endpoint declares who may call it. An endpoint without this metadata is refused (fail closed).</summary>
public sealed record EstrAccessMetadata(EstrAccess Access, string? Permission = null);

public static class EstrUserAccessor
{
    private const string Key = "estr.user";
    private const string ProblemKey = "estr.auth_problem";

    public static void Set(HttpContext http, EstrUser user) => http.Items[Key] = user;

    public static EstrUser? Get(HttpContext http) => http.Items.TryGetValue(Key, out var v) ? v as EstrUser : null;

    /// <summary>Why a presented session was not accepted (expired, revoked), for the 401 message.</summary>
    public static void SetProblem(HttpContext http, string code) => http.Items[ProblemKey] = code;

    public static string? Problem(HttpContext http) => http.Items.TryGetValue(ProblemKey, out var v) ? v as string : null;
}

public static class AccessExtensions
{
    public static TBuilder AllowAnonymousEstr<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(new EstrAccessMetadata(EstrAccess.Anonymous));

    public static TBuilder RequireEstrUser<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(new EstrAccessMetadata(EstrAccess.Authenticated));

    /// <summary>
    /// The coarse gate: the user must hold <paramref name="permission"/> somewhere, so a clerk without it is refused before
    /// the body is read. The handler demands it over the exact unit through <see cref="IAccessGuard"/>.
    /// </summary>
    public static TBuilder RequireEstrPermission<TBuilder>(this TBuilder builder, string permission)
        where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(new EstrAccessMetadata(EstrAccess.Permission, permission));

    /// <summary>After routing, tenancy and sessions: enforces the endpoint's declared access.</summary>
    public static IApplicationBuilder UseEstrAccess(this IApplicationBuilder app) =>
        app.Use(async (http, next) =>
        {
            var endpoint = http.GetEndpoint();
            if (endpoint is null)
            {
                await next(http);
                return;
            }

            var access = endpoint.Metadata.GetMetadata<EstrAccessMetadata>();
            if (access is null)
            {
                await EstrProblems.Problem(StatusCodes.Status403Forbidden, "access.undeclared", "هذا المسار لم يُعلن من يحق له استعماله، فرُفض. أبلغ فريق التطوير.").ExecuteAsync(http);
                return;
            }

            var user = EstrUserAccessor.Get(http);
            if ((access.Access is EstrAccess.Authenticated or EstrAccess.Permission) && user is null)
            {
                var problem = EstrUserAccessor.Problem(http);
                var message = problem is "session.idle" or "session.absolute"
                    ? "انتهت جلستك. سجّل الدخول من جديد."
                    : "يلزم تسجيل الدخول. سجّل الدخول ثم أعد المحاولة.";
                await EstrProblems.Problem(StatusCodes.Status401Unauthorized, problem ?? "identity.unauthenticated", message).ExecuteAsync(http);
                return;
            }

            if (access is { Access: EstrAccess.Permission, Permission: { } permission } && user is not null)
            {
                var guard = http.RequestServices.GetRequiredService<IAccessGuard>();
                if (!await guard.HoldsAnywhereAsync(http.CommandContext(), permission, http.RequestAborted))
                {
                    await EstrProblems.Problem(StatusCodes.Status403Forbidden, "access.denied", "ليست لديك صلاحية هذا الإجراء في أي وحدة. اطلبها ممن يدير الصلاحيات في مشروعك أو إدارتك.", new Dictionary<string, object?> { ["permission"] = permission }).ExecuteAsync(http);
                    return;
                }
            }

            await next(http);
        });
}
