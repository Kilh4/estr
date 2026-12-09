using Estr.Contracts.Abstractions;
using Estr.Application;
using Estr.Kernel;
using Estr.Platform.Identity.Domain;

namespace Estr.Platform.Identity.Application;

public sealed record LoginRequest(string? Username, string? Password, string? Client);

/// <summary>The live browser session the request's cookie carried, which a browser sign-in replaces (TD-057).</summary>
public sealed record ReplacedSession(Guid UserId, Guid SessionId);

public sealed record SignedIn(Guid UserId, string Username, string DisplayName, Guid SessionId, string Token, string CsrfToken, string Kind, int IdleMinutes, DateTime AbsoluteExpiresAt);

public abstract record LoginOutcome
{
    public sealed record Success(SignedIn Session) : LoginOutcome;

    public sealed record Failed : LoginOutcome;

    public sealed record Locked(int Minutes) : LoginOutcome;
}

/// <summary>
/// Sign-in (BR-SEC02, BR-SEC03). The throttle row of the name is locked first, so attempts on one name are serialised. A locked
/// name is refused even with the right password; an unknown name costs the same hashing time and locks the same way.
/// Failures are committed before the refusal is returned, so they count. A browser sign-in replaces the cookie, so the live
/// browser session that cookie carried ends in the same transaction (TD-057); a failed sign-in ends nothing.
/// </summary>
public sealed class LoginHandler(IUnitOfWorkFactory units, IIdentityStore store, IPasswordHasher hasher, TimeProvider clock)
{
    public async Task<LoginOutcome> HandleAsync(TenantId tenant, LoginRequest request, string? ip, string? userAgent, string correlationId, CancellationToken cancellationToken, ReplacedSession? replacing = null)
    {
        var key = UsernameKey.Of(request.Username);
        var password = request.Password is { Length: <= SecurityPolicy.MaxPasswordLength } p ? p : string.Empty;
        var kind = string.Equals(request.Client, SessionKinds.Device, StringComparison.Ordinal) ? SessionKinds.Device : SessionKinds.Browser;
        if (key is null)
        {
            hasher.Verify(password, hasher.DummyHash);
            return new LoginOutcome.Failed();
        }

        var context = new IdentityContext(tenant, "anonymous:login", correlationId);
        await using var unit = await units.BeginAsync(context, cancellationToken);
        var now = Now();
        var policy = await store.PolicyAsync(unit, cancellationToken);
        var throttle = await store.LockThrottleAsync(unit, key, cancellationToken);
        if (throttle.IsLocked(now))
        {
            var minutes = throttle.MinutesLeft(now);
            await unit.AuditAsync(new AuditEntry("identity.login.refused_locked", "username", key, new { minutes, ip }), cancellationToken);
            await unit.CommitAsync(cancellationToken);
            return new LoginOutcome.Locked(minutes);
        }

        var user = await store.FindUserByKeyAsync(unit, key, cancellationToken);
        var passwordOk = hasher.Verify(password, user?.PasswordHash ?? hasher.DummyHash);
        if (user is null || !passwordOk || !string.Equals(user.Status, "active", StringComparison.Ordinal))
        {
            var (next, lockedFor) = LockoutRule.AfterFailure(throttle, policy, now);
            await store.SaveThrottleAsync(unit, key, next, cancellationToken);
            await unit.AuditAsync(new AuditEntry("identity.login.failed", "username", key, new { exists = user is not null, failed = next.Failed, ip }), cancellationToken);
            if (lockedFor is { } m)
            {
                await unit.AuditAsync(new AuditEntry("identity.login.locked", "username", key, new { minutes = m, exists = user is not null, ip }), cancellationToken);
            }

            await unit.CommitAsync(cancellationToken);
            return new LoginOutcome.Failed();
        }

        context.Actor = "user:" + user.Id.ToString("D");
        await store.SaveThrottleAsync(unit, key, ThrottleState.Clear, cancellationToken);
        if (hasher.NeedsRehash(user.PasswordHash))
        {
            await store.UpgradeHashAsync(unit, user.Id, hasher.Hash(password), cancellationToken);
        }

        var token = Tokens.New();
        var csrf = Tokens.New();
        var sessionId = Guid.CreateVersion7(new DateTimeOffset(now));
        await store.InsertSessionAsync(unit, new NewSession(sessionId, user.Id, Tokens.HashOf(token), Tokens.HashOf(csrf), kind, Trim(userAgent, 300), Trim(ip, 64), now), cancellationToken);
        context.SessionId = sessionId;
        if (kind == SessionKinds.Browser && replacing is { } old
            && await store.RevokeSessionAsync(unit, old.UserId, old.SessionId, "logout", now, cancellationToken))
        {
            await unit.AuditAsync(new AuditEntry("identity.session.replaced", "session", old.SessionId.ToString(), new { user = old.UserId, by = sessionId }), cancellationToken);
        }

        await unit.AuditAsync(new AuditEntry("identity.login.succeeded", "session", sessionId.ToString(), new { kind, ip, agent = Trim(userAgent, 300) }), cancellationToken);
        await unit.CommitAsync(cancellationToken);
        return new LoginOutcome.Success(new SignedIn(user.Id, user.Username, user.DisplayName, sessionId, token, csrf, kind, policy.IdleMinutes, now.AddHours(policy.AbsoluteHours)));
    }

    private DateTime Now()
    {
        var utc = clock.GetUtcNow().UtcDateTime;
        return new DateTime(utc.Ticks - (utc.Ticks % 10), DateTimeKind.Utc);
    }

    private static string? Trim(string? value, int max) => value is null ? null : value.Length <= max ? value : value[..max];
}
