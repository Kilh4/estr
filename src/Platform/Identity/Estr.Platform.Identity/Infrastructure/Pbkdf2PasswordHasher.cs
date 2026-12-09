using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Estr.Platform.Identity.Application;

namespace Estr.Platform.Identity.Infrastructure;

/// <summary>
/// PBKDF2-HMAC-SHA256 with a 16-byte random salt per password (ADR-password-hashing, fallback clause: .NET has no first-party
/// Argon2id). Stored as "pbkdf2-sha256$&lt;iterations&gt;$&lt;salt&gt;$&lt;hash&gt;" so the cost can rise and old hashes upgrade at sign-in.
/// </summary>
public sealed class Pbkdf2PasswordHasher : IPasswordHasher
{
    /// <summary>OWASP Password Storage Cheat Sheet minimum for PBKDF2-HMAC-SHA256 (checked 2026-11-17).</summary>
    public const int ProductionIterations = 600_000;

    private const string Scheme = "pbkdf2-sha256";
    private const int SaltBytes = 16;
    private const int HashBytes = 32;
    private readonly int iterations;
    private readonly Lazy<string> dummy;

    public Pbkdf2PasswordHasher(int iterations)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(iterations, 1000);
        this.iterations = iterations;
        dummy = new Lazy<string>(() => Hash(Convert.ToHexString(RandomNumberGenerator.GetBytes(16))));
    }

    public string DummyHash => dummy.Value;

    public string Hash(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        var hash = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, iterations, HashAlgorithmName.SHA256, HashBytes);
        return string.Join('$', Scheme, iterations.ToString(CultureInfo.InvariantCulture), Convert.ToBase64String(salt), Convert.ToBase64String(hash));
    }

    public bool Verify(string password, string storedHash)
    {
        if (!TryParse(storedHash, out var count, out var salt, out var expected))
        {
            return false;
        }

        var actual = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, count, HashAlgorithmName.SHA256, expected.Length);
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }

    public bool NeedsRehash(string storedHash) => !TryParse(storedHash, out var count, out _, out _) || count < iterations;

    private static bool TryParse(string stored, out int count, out byte[] salt, out byte[] hash)
    {
        count = 0;
        salt = [];
        hash = [];
        var parts = stored.Split('$');
        if (parts.Length != 4 || !string.Equals(parts[0], Scheme, StringComparison.Ordinal)
            || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out count) || count < 1000)
        {
            return false;
        }

        try
        {
            salt = Convert.FromBase64String(parts[2]);
            hash = Convert.FromBase64String(parts[3]);
            return salt.Length >= SaltBytes && hash.Length >= HashBytes;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
