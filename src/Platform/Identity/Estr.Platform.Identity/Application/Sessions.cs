using Estr.Contracts.Abstractions;
using Estr.Application;
using Estr.Kernel;
using Estr.Platform.Identity.Domain;

namespace Estr.Platform.Identity.Application;

public abstract record SessionCheck
{
    public sealed record Valid(SessionRecord Session) : SessionCheck;

    public sealed record Expired(string Reason) : SessionCheck;

    public sealed record Unknown : SessionCheck;
}

/// <summary>The two kinds of session and the only transport each is accepted from (SEC-2): browser = the HttpOnly cookie, device = Bearer.</summary>
public static class SessionKinds
{
    public const string Browser = "browser";
    public const string Device = "device";
}

/// <summary>
/// Every request with a token: the session must exist, be live, be of the kind its transport carries, belong to an active user, and be
/// inside its idle and absolute limits. A session sent over the other kind's transport is unknown before anything else happens: it is
/// neither expired, revoked nor touched, so the wrong transport can neither keep a session alive nor learn its state (SEC-2).
/// </summary>
public sealed class SessionAuthenticator(IUnitOfWorkFactory units, IIdentityStore store, TimeProvider clock)
{
    public async Task<SessionCheck> AuthenticateAsync(TenantId tenant, string token, string expectedKind, string correlationId, CancellationToken cancellationToken)
    {
        var context = new IdentityContext(tenant, "system:sessions", correlationId);
        await using var unit = await units.BeginAsync(context, cancellationToken);
        var session = await store.FindSessionByTokenHashAsync(unit, Tokens.HashOf(token), cancellationToken);
        if (session is null || session.RevokedAt is not null || !string.Equals(session.UserStatus, "active", StringComparison.Ordinal)
            || !string.Equals(session.Kind, expectedKind, StringComparison.Ordinal))
        {
            return new SessionCheck.Unknown();
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var policy = await store.PolicyAsync(unit, cancellationToken);
        var reason = SessionRules.ExpiryReason(session.CreatedAt, session.LastSeenAt, now, policy);
        if (reason is not null)
        {
            context.Actor = "user:" + session.UserId.ToString("D");
            await store.RevokeSessionAsync(unit, session.UserId, session.Id, reason, now, cancellationToken);
            await unit.AuditAsync(new AuditEntry("identity.session.expired", "session", session.Id.ToString(), new { reason }), cancellationToken);
            await unit.CommitAsync(cancellationToken);
            return new SessionCheck.Expired(reason);
        }

        if (SessionRules.ShouldTouch(session.LastSeenAt, now))
        {
            await store.TouchSessionAsync(unit, session.Id, now, cancellationToken);
            await unit.CommitAsync(cancellationToken);
        }

        return new SessionCheck.Valid(session);
    }
}

public sealed record SessionView(Guid Id, string Kind, string? UserAgent, string? Ip, DateTime CreatedAt, DateTime LastSeenAt, bool Current);

/// <summary>BR-SEC06: list own sessions, sign out one or all others, sign out the current one.</summary>
public sealed class SessionsHandler(IUnitOfWorkFactory units, IIdentityStore store, TimeProvider clock)
{
    public async Task<IReadOnlyList<SessionView>> ListAsync(ICommandContext context, Guid userId, Guid currentSessionId, CancellationToken cancellationToken)
    {
        await using var unit = await units.BeginAsync(context, cancellationToken);
        var list = await store.ActiveSessionsAsync(unit, userId, cancellationToken);
        return list.Select(s => new SessionView(s.Id, s.Kind, s.UserAgent, s.Ip, s.CreatedAt, s.LastSeenAt, s.Id == currentSessionId)).ToList();
    }

    public async Task LogoutAsync(ICommandContext context, Guid userId, Guid sessionId, CancellationToken cancellationToken)
    {
        await using var unit = await units.BeginAsync(context, cancellationToken);
        if (await store.RevokeSessionAsync(unit, userId, sessionId, "logout", clock.GetUtcNow().UtcDateTime, cancellationToken))
        {
            await unit.AuditAsync(new AuditEntry("identity.logout", "session", sessionId.ToString(), new { }), cancellationToken);
        }

        await unit.CommitAsync(cancellationToken);
    }

    public async Task SignOutAsync(ICommandContext context, Guid userId, Guid currentSessionId, Guid sessionId, CancellationToken cancellationToken)
    {
        if (sessionId == currentSessionId)
        {
            throw new DomainException("identity.session_is_current", "هذه جلستك الحالية؛ استخدم «خروج».");
        }

        await using var unit = await units.BeginAsync(context, cancellationToken);
        if (!await store.RevokeSessionAsync(unit, userId, sessionId, "signed_out_by_user", clock.GetUtcNow().UtcDateTime, cancellationToken))
        {
            throw new SessionNotFoundException();
        }

        await unit.AuditAsync(new AuditEntry("identity.session.signed_out", "session", sessionId.ToString(), new { }), cancellationToken);
        await unit.CommitAsync(cancellationToken);
    }

    public async Task<int> SignOutOthersAsync(ICommandContext context, Guid userId, Guid currentSessionId, CancellationToken cancellationToken)
    {
        await using var unit = await units.BeginAsync(context, cancellationToken);
        var count = await store.RevokeOtherSessionsAsync(unit, userId, currentSessionId, "signed_out_by_user", clock.GetUtcNow().UtcDateTime, cancellationToken);
        await unit.AuditAsync(new AuditEntry("identity.session.signed_out_others", "user", userId.ToString(), new { count }), cancellationToken);
        await unit.CommitAsync(cancellationToken);
        return count;
    }

    /// <summary>
    /// A new CSRF token for the caller's own browser session (SEC-1). A browser tab keeps its token in sessionStorage, so a tab opened
    /// on its own has the shared cookie but no token; it asks for one here instead of being stuck at sign-in. The old token stops
    /// working (other tabs renew the same way on their next 403 identity.csrf). Device sessions have no CSRF token: refused.
    /// </summary>
    public async Task<string> RenewCsrfAsync(ICommandContext context, Guid userId, Guid sessionId, CancellationToken cancellationToken)
    {
        await using var unit = await units.BeginAsync(context, cancellationToken);
        var token = Tokens.New();
        if (!await store.ReplaceCsrfAsync(unit, userId, sessionId, Tokens.HashOf(token), cancellationToken))
        {
            throw new DomainException("identity.csrf_not_browser", "هذه الجلسة ليست جلسة متصفح، فلا رمز تحقق لها.");
        }

        await unit.AuditAsync(new AuditEntry("identity.session.csrf_renewed", "session", sessionId.ToString(), new { }), cancellationToken);
        await unit.CommitAsync(cancellationToken);
        return token;
    }
}

/// <summary>Another user's session, or none: answered 404 so its existence is not revealed.</summary>
public sealed class SessionNotFoundException : Exception
{
    public SessionNotFoundException()
        : base("الجلسة غير موجودة.")
    {
    }

    public SessionNotFoundException(string message)
        : base(message)
    {
    }

    public SessionNotFoundException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
