using Estr.Application;
using Estr.Kernel;
using Estr.Platform.Identity.Domain;

namespace Estr.Platform.Identity.Application;

public sealed record ChangePassword(string? CurrentPassword, string? NewPassword);

/// <summary>
/// BR-SEC05 and BR-SEC10: a wrong current password counts toward the lockout like a failed sign-in; the new one passes the policy
/// and is none of the last <see cref="SecurityPolicy.History"/> (the current one included). Other sessions are signed out (new behaviour).
/// Not idempotency-keyed: the body carries secrets and must not be fingerprinted into the database.
/// </summary>
public sealed class ChangePasswordHandler(IUnitOfWorkFactory units, IIdentityStore store, IPasswordHasher hasher, TimeProvider clock)
{
    public async Task HandleAsync(ICommandContext context, Guid userId, Guid currentSessionId, ChangePassword command, CancellationToken cancellationToken)
    {
        await using var unit = await units.BeginAsync(context, cancellationToken);
        var now = clock.GetUtcNow().UtcDateTime;
        var policy = await store.PolicyAsync(unit, cancellationToken);
        var user = await store.FindUserByIdForUpdateAsync(unit, userId, cancellationToken)
            ?? throw new InvalidOperationException("The signed-in user no longer exists.");
        var throttle = await store.LockThrottleAsync(unit, user.UsernameKey, cancellationToken);
        var current = command.CurrentPassword is { Length: <= SecurityPolicy.MaxPasswordLength } c ? c : string.Empty;
        if (throttle.IsLocked(now) || !hasher.Verify(current, user.PasswordHash))
        {
            var (next, lockedFor) = throttle.IsLocked(now) ? (throttle, (int?)null) : LockoutRule.AfterFailure(throttle, policy, now);
            await store.SaveThrottleAsync(unit, user.UsernameKey, next, cancellationToken);
            await unit.AuditAsync(new AuditEntry("identity.password.wrong_current", "user", user.Id.ToString(), new { failed = next.Failed, locked = lockedFor }), cancellationToken);
            await unit.CommitAsync(cancellationToken);
            throw new DomainException("identity.password_current_wrong", "كلمة المرور الحالية غير صحيحة.");
        }

        PasswordRules.Validate(command.NewPassword, user.Username, policy);
        var newPassword = command.NewPassword!;
        if (policy.History > 0)
        {
            var recent = new List<string> { user.PasswordHash };
            recent.AddRange(await store.PreviousHashesAsync(unit, user.Id, policy.History - 1, cancellationToken));
            if (recent.Any(h => hasher.Verify(newPassword, h)))
            {
                throw new DomainException("identity.password_history", $"لا تُعاد كلمة مرور من آخر {policy.History} كلمات استعملتها.");
            }
        }

        await store.ReplacePasswordAsync(unit, user.Id, user.PasswordHash, hasher.Hash(newPassword), now, cancellationToken);
        var others = await store.RevokeOtherSessionsAsync(unit, user.Id, currentSessionId, "password_changed", now, cancellationToken);
        await unit.AuditAsync(new AuditEntry("identity.password.changed", "user", user.Id.ToString(), new { signedOutSessions = others }), cancellationToken);
        await unit.CommitAsync(cancellationToken);
    }
}

public sealed record CreateUser(string? Username, string? DisplayName, string? Password, bool SystemAdmin = false);

/// <summary>Creates a user (bootstrap by the migrator now; by an administrator with permission from slice 10).</summary>
public sealed class CreateUserHandler(IUnitOfWorkFactory units, IIdentityStore store, IPasswordHasher hasher, TimeProvider clock)
{
    public async Task<Guid> HandleAsync(ICommandContext context, CreateUser command, CancellationToken cancellationToken)
    {
        var username = UsernameKey.Validate(command.Username);
        var display = command.DisplayName?.Trim();
        if (string.IsNullOrEmpty(display) || display.Length > 200)
        {
            throw new DomainException("identity.display_name_invalid", "اكتب اسم المستخدم الظاهر (حتى 200 حرف).");
        }

        await using var unit = await units.BeginAsync(context, cancellationToken);
        var policy = await store.PolicyAsync(unit, cancellationToken);
        PasswordRules.Validate(command.Password, username, policy);
        var key = UsernameKey.Of(username)!;
        if (await store.FindUserByKeyAsync(unit, key, cancellationToken) is not null)
        {
            throw new DomainException("identity.username_taken", "اسم المستخدم مستخدم بالفعل. اختر اسمًا آخر.");
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var id = Guid.CreateVersion7(new DateTimeOffset(now));
        await store.InsertUserAsync(unit, new UserRecord(id, username, key, display, hasher.Hash(command.Password!), "active"), command.SystemAdmin, now, context.Actor, cancellationToken);
        await unit.AuditAsync(new AuditEntry("identity.user.created", "user", id.ToString(), new { username, display, systemAdmin = command.SystemAdmin }), cancellationToken);
        await unit.CommitAsync(cancellationToken);
        return id;
    }
}

/// <summary>
/// Grants or removes the system-administrator flag. Bootstrap only (the migrator), until slice 10 gives it to an
/// administrator under the no-escalation rule. Audited, and the session sees the change at its next request.
/// </summary>
public sealed class SetSystemAdminHandler(IUnitOfWorkFactory units, IIdentityStore store)
{
    public async Task HandleAsync(ICommandContext context, string? username, bool isSystemAdmin, CancellationToken cancellationToken)
    {
        var key = UsernameKey.Of(username) ?? throw new DomainException("identity.username_invalid", "اكتب اسم المستخدم.");
        await using var unit = await units.BeginAsync(context, cancellationToken);
        if (!await store.SetSystemAdminAsync(unit, key, isSystemAdmin, cancellationToken))
        {
            throw new DomainException("identity.user_not_found", "لا يوجد مستخدم بهذا الاسم في المنشأة.");
        }

        await unit.AuditAsync(new AuditEntry("identity.user.system_admin_set", "user", key, new { systemAdmin = isSystemAdmin }), cancellationToken);
        await unit.CommitAsync(cancellationToken);
    }
}
