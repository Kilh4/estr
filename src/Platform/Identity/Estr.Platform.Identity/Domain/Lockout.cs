namespace Estr.Platform.Identity.Domain;

/// <summary>Failed sign-ins of one user name (whether the user exists or not).</summary>
public sealed record ThrottleState(int Failed, int Locks, DateTime? LockedUntil, DateTime? LastFailureAt)
{
    public static ThrottleState Clear { get; } = new(0, 0, null, null);

    public bool IsLocked(DateTime now) => LockedUntil is { } until && until > now;

    /// <summary>Minutes left, rounded up, as ESTR 5.0 shows them.</summary>
    public int MinutesLeft(DateTime now) => LockedUntil is { } until && until > now ? (int)(((until - now).Ticks + TimeSpan.TicksPerMinute - 1) / TimeSpan.TicksPerMinute) : 0;
}

/// <summary>
/// BR-SEC02: after <see cref="SecurityPolicy.LockAfter"/> failures the name is locked for LockMinutes × 2^locks, capped at
/// LockMaxMinutes; failures older than the failure window start over, and the doubling is remembered for LockMemoryDays.
/// Recorded from ESTR 5.0 (golden/_recorded, security10) and legacy/server/security.cjs loginFailed.
/// </summary>
public static class LockoutRule
{
    public static (ThrottleState Next, int? LockedForMinutes) AfterFailure(ThrottleState state, SecurityPolicy policy, DateTime now)
    {
        var sinceLast = state.LastFailureAt is { } last ? now - last : TimeSpan.MaxValue;
        var failed = (sinceLast > TimeSpan.FromHours(policy.FailureWindowHours) ? 0 : state.Failed) + 1;
        var locks = sinceLast > TimeSpan.FromDays(policy.LockMemoryDays) ? 0 : state.Locks;
        if (failed < policy.LockAfter)
        {
            return (new ThrottleState(failed, locks, state.LockedUntil, now), null);
        }

        // 2^locks in integer arithmetic, bounded so it cannot overflow.
        var minutes = (long)policy.LockMinutes << Math.Min(locks, 20);
        var lockedFor = (int)Math.Min(minutes, policy.LockMaxMinutes);
        return (new ThrottleState(0, locks + 1, now.AddMinutes(lockedFor), now), lockedFor);
    }
}
