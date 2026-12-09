namespace Estr.Platform.Identity.Domain;

/// <summary>
/// The list of passwords everyone tries first, as data. The Domain never reads it from anywhere (no I/O in the Domain, FF-03);
/// Infrastructure loads it once and hands it in. Entries are lower-case: the rule compares the lower-cased candidate.
/// </summary>
public sealed class CommonPasswords(IReadOnlySet<string> lowerCaseWords)
{
    public int Count => lowerCaseWords.Count;

    /// <summary>Whether the lower-cased candidate is on the list.</summary>
    public bool Contains(string lowerCasePassword) => lowerCaseWords.Contains(lowerCasePassword);
}
