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
}
