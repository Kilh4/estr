namespace Estr.Platform.Identity.Domain;

/// <summary>The tenant's security policy, read from table security_policy (data, not code: constitution 17).</summary>
public sealed record SecurityPolicy(
    int MinLength,
    int Classes,
    int History,
    int LockAfter,
    int LockMinutes,
    int LockMaxMinutes,
    int FailureWindowHours,
    int LockMemoryDays,
    int IdleMinutes,
    int AbsoluteHours)
{
    public const int MaxPasswordLength = 256;
}
