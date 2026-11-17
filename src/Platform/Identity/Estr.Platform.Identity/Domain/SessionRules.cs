namespace Estr.Platform.Identity.Domain;

/// <summary>BR-SEC06: a session ends after IdleMinutes without activity or AbsoluteHours after it started, whichever comes first.</summary>
public static class SessionRules
{
    public static string? ExpiryReason(DateTime createdAt, DateTime lastSeenAt, DateTime now, SecurityPolicy policy)
    {
        if (now - lastSeenAt > TimeSpan.FromMinutes(policy.IdleMinutes))
        {
            return "idle";
        }

        return now - createdAt > TimeSpan.FromHours(policy.AbsoluteHours) ? "absolute" : null;
    }

    /// <summary>Activity is written at most once a minute, so a busy screen does not write a row per request.</summary>
    public static bool ShouldTouch(DateTime lastSeenAt, DateTime now) => now - lastSeenAt >= TimeSpan.FromMinutes(1);
}
