using System.Text;
using System.Text.RegularExpressions;
using Estr.Kernel;

namespace Estr.Platform.Identity.Domain;

/// <summary>
/// User names (owner, D101, 2026-12-09): English letters, digits, dot, underscore and dash only, normalised with NFKC and
/// compared without case, so a look-alike (full-width "ａdmin") folds onto the name it imitates and is refused as taken.
/// The display name stays free. The text is data, never a query.
/// </summary>
public static partial class UsernameKey
{
    /// <summary>The comparison key, or null when the text cannot be a user name (it then fails like a wrong password).</summary>
    public static string? Of(string? username)
    {
        var name = Fold(username);
        return name.Length is 0 or > 80 ? null : name.ToLowerInvariant();
    }

    /// <summary>Rules for a new user name: 2 to 64 English letters, digits, dot, underscore or dash, after NFKC.</summary>
    public static string Validate(string? username)
    {
        var name = Fold(username);
        if (!Allowed().IsMatch(name))
        {
            throw new DomainException("identity.username_invalid", "اسم المستخدم من 2 إلى 64 حرفًا: حروف إنجليزية وأرقام والنقطة و_ والشرطة فقط. الاسم الظاهر يُكتب بأي لغة.");
        }

        return name;
    }

    /// <summary>NFKC then trim. Text that is not valid Unicode (a lone surrogate) cannot be a name: it folds to empty.</summary>
    private static string Fold(string? username)
    {
        try
        {
            return (username ?? string.Empty).Normalize(NormalizationForm.FormKC).Trim();
        }
        catch (ArgumentException)
        {
            return string.Empty;
        }
    }

    [GeneratedRegex(@"^[A-Za-z0-9._-]{2,64}\z", RegexOptions.CultureInvariant)]
    private static partial Regex Allowed();
}
