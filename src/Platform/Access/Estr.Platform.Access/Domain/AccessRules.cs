using System.Text.RegularExpressions;
using Estr.Kernel;

namespace Estr.Platform.Access.Domain;

/// <summary>A permission in the catalog. Scope is where it may be granted: any unit, or the head office only.</summary>
public sealed record PermissionEntry(string Code, string Module, string Name, PermissionScope Scope);

public enum PermissionScope
{
    Unit,
    Company,
}

/// <summary>A job described as permissions. System roles come with the product and never change.</summary>
public sealed record Role(string Code, string Name, string Description, bool IsSystem, IReadOnlyList<string> Permissions);

/// <summary>A user's role over a unit and everything under it, for a time.</summary>
public sealed record Assignment(
    Guid Id, Guid UserId, string RoleCode, Guid UnitId, DateTime ValidFrom, DateTime? ValidTo, DateTime GrantedAt, string GrantedBy,
    DateTime? RevokedAt, string? RevokedBy)
{
    public bool IsLive(DateTime now) => RevokedAt is null && ValidFrom <= now && (ValidTo is null || ValidTo > now);
}

/// <summary>The rules of granting (docs/business-rules/access.md).</summary>
public static partial class AccessRules
{
    public const string SystemAdministrator = "system_administrator";

    /// <summary>
    /// BR-ACC02, no escalation: the permissions of <paramref name="role"/> that the grantor does not hold over the target
    /// unit. Granting is allowed only when this is empty; the list is what the refusal names.
    /// </summary>
    public static IReadOnlyList<string> NotHeld(IEnumerable<string> role, IReadOnlySet<string> heldOverUnit)
    {
        ArgumentNullException.ThrowIfNull(heldOverUnit);
        return role.Where(p => !heldOverUnit.Contains(p)).Order(StringComparer.Ordinal).ToList();
    }

    /// <summary>BR-ACC05: a temporary grant ends in the future, and not before it starts.</summary>
    public static DateTime? ValidTo(DateTimeOffset? validTo, DateTime now)
    {
        if (validTo is null)
        {
            return null;
        }

        // An offset sent by the client is honoured, never relabelled (review finding 14).
        var end = validTo.Value.UtcDateTime;
        if (end <= now)
        {
            throw new DomainException("access.valid_to_past", "تاريخ انتهاء الدور يجب أن يكون في المستقبل. صحّحه أو اتركه فارغًا لدور بلا انتهاء.");
        }

        return end;
    }

    public static string RoleCode(string? code)
    {
        var value = code?.Trim().ToLowerInvariant() ?? string.Empty;
        if (!RoleCodePattern().IsMatch(value))
        {
            throw new DomainException("access.role_code_invalid", "رمز الدور حروف إنجليزية صغيرة وأرقام وشرطة سفلية، من 2 إلى 50، ويبدأ بحرف (مثل site_storekeeper).");
        }

        return value;
    }

    public static string RoleName(string? name)
    {
        var value = name?.Trim() ?? string.Empty;
        if (value.Length is 0 or > 100)
        {
            throw new DomainException("access.role_name_invalid", "اسم الدور مطلوب، ولا يزيد عن 100 حرف.");
        }

        return value;
    }

    public static string Description(string? description)
    {
        var value = description?.Trim() ?? string.Empty;
        if (value.Length > 500)
        {
            throw new DomainException("access.role_description_invalid", "وصف الدور لا يزيد عن 500 حرف.");
        }

        return value;
    }

    [GeneratedRegex("^[a-z][a-z0-9_]{1,49}$", RegexOptions.CultureInvariant)]
    private static partial Regex RoleCodePattern();
}
