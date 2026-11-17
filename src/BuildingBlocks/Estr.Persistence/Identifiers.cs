using System.Text.RegularExpressions;

namespace Estr.Persistence;

/// <summary>SQL identifiers that cannot be parameters (schema and role names) are validated, then quoted.</summary>
public static partial class Identifiers
{
    public static string Quote(string identifier)
    {
        if (!SafeIdentifier().IsMatch(identifier))
        {
            throw new ArgumentException($"Unsafe SQL identifier: '{identifier}'.", nameof(identifier));
        }

        return "\"" + identifier + "\"";
    }

    public static bool IsSafe(string identifier) => SafeIdentifier().IsMatch(identifier);

    /// <summary>The identifier itself once checked: for a file or folder name built from a tenant code.</summary>
    public static string Name(string identifier) =>
        SafeIdentifier().IsMatch(identifier) ? identifier : throw new ArgumentException($"Unsafe identifier: '{identifier}'.", nameof(identifier));

    [GeneratedRegex("^[a-z_][a-z0-9_]{0,62}$", RegexOptions.CultureInvariant)]
    private static partial Regex SafeIdentifier();
}
