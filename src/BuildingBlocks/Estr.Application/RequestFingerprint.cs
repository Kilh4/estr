using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Estr.Application;

/// <summary>Body fingerprint for idempotency: SHA-256 of the command serialised with a fixed property order.</summary>
public static class RequestFingerprint
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { WriteIndented = false };

    public static string Of<T>(T command)
    {
        var json = JsonSerializer.Serialize(command, Options);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(json)));
    }

    /// <summary>
    /// The fingerprint bound to who sent it, still 64 hex characters: another user who reuses a key with the same body is
    /// refused (<c>idempotency.key_reused</c>) instead of being handed the first user's answer (review finding 7).
    /// </summary>
    public static string ForActor(string actor, string fingerprint) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(actor.Length + ":" + actor + "|" + fingerprint)));
}
