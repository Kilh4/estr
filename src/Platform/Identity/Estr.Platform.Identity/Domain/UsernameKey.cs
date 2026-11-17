using System.Text;
using System.Text.RegularExpressions;
using Estr.Kernel;

namespace Estr.Platform.Identity.Domain;

/// <summary>User names compare case-insensitively after NFC normalisation (ESTR 5.0 rule). The text is data, never a query.</summary>
public static partial class UsernameKey
{
    /// <summary>The comparison key, or null when the text cannot be a user name (it then fails like a wrong password).</summary>
    public static string? Of(string? username)
    {
        var name = username?.Trim().Normalize(NormalizationForm.FormC);
        return string.IsNullOrEmpty(name) || name.Length > 80 ? null : name.ToLowerInvariant();
    }

    /// <summary>Rules for a new user name: 2 to 64 letters, digits, dot, dash, underscore or @.</summary>
    public static string Validate(string? username)
    {
        var name = username?.Trim().Normalize(NormalizationForm.FormC) ?? string.Empty;
        if (!Allowed().IsMatch(name))
        {
            throw new DomainException("identity.username_invalid", "اسم المستخدم من 2 إلى 64 حرفًا: حروف وأرقام والنقطة والشرطة و_ و@ فقط.");
        }

        return name;
    }

    [GeneratedRegex(@"^[\p{L}\p{Nd}._@-]{2,64}$", RegexOptions.CultureInvariant)]
    private static partial Regex Allowed();
}
