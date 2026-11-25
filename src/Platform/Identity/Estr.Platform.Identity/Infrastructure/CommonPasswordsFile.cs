using Estr.Platform.Identity.Domain;

namespace Estr.Platform.Identity.Infrastructure;

/// <summary>Loads the embedded common-password list (Domain/common-passwords.txt, ESTR 5.0's list) once and keeps it; the Domain only receives the result.</summary>
public static class CommonPasswordsFile
{
    private const string ResourceName = "common-passwords.txt";

    private static readonly Lazy<CommonPasswords> Cached = new(Read);

    public static CommonPasswords Load() => Cached.Value;

    private static CommonPasswords Read()
    {
        using var stream = typeof(CommonPasswordsFile).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"{ResourceName} is not embedded.");
        using var reader = new StreamReader(stream);
        var words = reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.Ordinal);
        return new CommonPasswords(words);
    }
}
