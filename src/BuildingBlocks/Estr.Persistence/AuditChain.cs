using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Estr.Persistence;

/// <summary>
/// Hash of one audit line: SHA-256 over the previous hash and every stored field, each written as
/// "&lt;UTF-8 byte length&gt;:&lt;value&gt;\n" so that no field boundary is ambiguous; a null field is written "-1:\n". Hex, lower case.
/// </summary>
public static class AuditChain
{
    public const string Genesis = "0000000000000000000000000000000000000000000000000000000000000000";

    public static string Hash(
        string previousHash, Guid tenantId, long seq, DateTime occurredAtUtc, string actor, string? onBehalfOf,
        string correlationId, string action, string entity, string entityId, string data)
    {
        var sb = new StringBuilder();
        foreach (var field in new string?[]
                 {
                     previousHash, tenantId.ToString("D"), seq.ToString(CultureInfo.InvariantCulture), Timestamp(occurredAtUtc),
                     actor, onBehalfOf, correlationId, action, entity, entityId, data,
                 })
        {
            if (field is null)
            {
                sb.Append("-1:\n");
                continue;
            }

            sb.Append(Encoding.UTF8.GetByteCount(field).ToString(CultureInfo.InvariantCulture)).Append(':').Append(field).Append('\n');
        }

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())));
    }

    /// <summary>PostgreSQL keeps microseconds; the hash uses exactly what is stored.</summary>
    public static DateTime TruncateToMicroseconds(DateTimeOffset value)
    {
        var utc = value.UtcDateTime;
        return new DateTime(utc.Ticks - (utc.Ticks % 10), DateTimeKind.Utc);
    }

    public static string Timestamp(DateTime utc) =>
        DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToString("yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'", CultureInfo.InvariantCulture);
}
