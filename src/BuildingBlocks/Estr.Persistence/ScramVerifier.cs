using System.Security.Cryptography;
using System.Text;

namespace Estr.Persistence;

/// <summary>
/// A PostgreSQL SCRAM-SHA-256 password verifier computed on the client (RFC 5802 §3, RFC 7677), so that a role's password never
/// travels to the server, and never reaches its log on an error (TD-010). Format, as stored in pg_authid.rolpassword:
/// <c>SCRAM-SHA-256$&lt;iterations&gt;:&lt;salt&gt;$&lt;StoredKey&gt;:&lt;ServerKey&gt;</c> (all base64).
/// </summary>
public static class ScramVerifier
{
    /// <summary>PostgreSQL's own default (scram_iterations); fewer are refused.</summary>
    public const int MinIterations = 4096;

    public const int SaltBytes = 16;

    /// <summary>A verifier with a fresh random salt.</summary>
    public static string Create(string password, int iterations = MinIterations) =>
        Create(password, RandomNumberGenerator.GetBytes(SaltBytes), iterations);

    /// <summary>A verifier with the given salt (tests and known vectors).</summary>
    public static string Create(string password, byte[] salt, int iterations)
    {
        var keys = Keys(password, salt, iterations);
        return $"SCRAM-SHA-256${iterations}:{Convert.ToBase64String(salt)}${Convert.ToBase64String(keys.StoredKey)}:{Convert.ToBase64String(keys.ServerKey)}";
    }

    /// <summary>StoredKey = H(HMAC(SaltedPassword, "Client Key")), ServerKey = HMAC(SaltedPassword, "Server Key"); ClientKey returned for proofs.</summary>
    public static (byte[] ClientKey, byte[] StoredKey, byte[] ServerKey) Keys(string password, byte[] salt, int iterations)
    {
        ArgumentNullException.ThrowIfNull(password);
        ArgumentNullException.ThrowIfNull(salt);
        if (iterations < MinIterations)
        {
            throw new ArgumentOutOfRangeException(nameof(iterations), $"SCRAM needs at least {MinIterations} iterations.");
        }

        if (salt.Length < SaltBytes)
        {
            throw new ArgumentException($"The salt must have at least {SaltBytes} bytes.", nameof(salt));
        }

        var salted = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(Prepared(password)), salt, iterations, HashAlgorithmName.SHA256, 32);
        var clientKey = HMACSHA256.HashData(salted, "Client Key"u8);
        return (clientKey, SHA256.HashData(clientKey), HMACSHA256.HashData(salted, "Server Key"u8));
    }

    /// <summary>True when <paramref name="text"/> has the exact shape of a SCRAM-SHA-256 verifier (so it is never taken for a plain password).</summary>
    public static bool IsVerifier(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var parts = text.Split('$');
        if (parts.Length != 3 || parts[0] != "SCRAM-SHA-256")
        {
            return false;
        }

        var head = parts[1].Split(':');
        var keys = parts[2].Split(':');
        return head.Length == 2 && keys.Length == 2
            && int.TryParse(head[0], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) && n >= MinIterations
            && IsBase64(head[1], SaltBytes) && IsBase64(keys[0], 32) && IsBase64(keys[1], 32);
    }

    private static bool IsBase64(string text, int minBytes)
    {
        var buffer = new byte[text.Length];
        return Convert.TryFromBase64String(text, buffer, out var written) && written >= minBytes;
    }

    /// <summary>
    /// PostgreSQL applies SASLprep to the password; for printable ASCII it is the identity. Anything else is refused rather than
    /// risk a verifier the server would compute differently (a role nobody can sign in as). Generated secrets are hex.
    /// </summary>
    private static string Prepared(string password)
    {
        foreach (var c in password)
        {
            if (c < 0x21 || c > 0x7E)
            {
                throw new ArgumentException("A database role password must be printable ASCII without spaces (make-secrets writes hex).", nameof(password));
            }
        }

        return password;
    }
}
