using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Estr.Persistence;

/// <summary>
/// Hash of one audit line: SHA-256 over the previous hash and every stored field, each written as
/// "&lt;UTF-8 byte length&gt;:&lt;value&gt;\n" so that no field boundary is ambiguous; a null field is written "-1:\n". Hex, lower case.
/// Version 1 (lines written before slice 11) has eleven fields. Version 2 starts with the field "2" and adds the session the
/// line was written in, so "from which device and address" is protected too. A line keeps the version it was written with.
/// </summary>
public static class AuditChain
{
    public const string Genesis = "0000000000000000000000000000000000000000000000000000000000000000";

    public const short CurrentVersion = 2;

    /// <summary>Version 1, kept so lines written before slice 11 still verify.</summary>
    public static string Hash(
        string previousHash, Guid tenantId, long seq, DateTime occurredAtUtc, string actor, string? onBehalfOf,
        string correlationId, string action, string entity, string entityId, string data) =>
        Digest([
            previousHash, tenantId.ToString("D"), seq.ToString(CultureInfo.InvariantCulture), Timestamp(occurredAtUtc),
            actor, onBehalfOf, correlationId, action, entity, entityId, data,
        ]);

    public static string Hash(AuditLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return line.HashVersion switch
        {
            1 => Hash(line.PrevHash, line.TenantId, line.Seq, line.OccurredAt, line.Actor, line.OnBehalfOf, line.CorrelationId, line.Action, line.Entity, line.EntityId, line.Data),
            2 => Digest([
                "2", line.PrevHash, line.TenantId.ToString("D"), line.Seq.ToString(CultureInfo.InvariantCulture), Timestamp(line.OccurredAt),
                line.Actor, line.OnBehalfOf, line.CorrelationId, line.Action, line.Entity, line.EntityId, line.Data, line.SessionId?.ToString("D"),
            ]),
            _ => throw new ArgumentOutOfRangeException(nameof(line), $"Unknown audit hash version {line.HashVersion}."),
        };
    }

    /// <summary>PostgreSQL keeps microseconds; the hash uses exactly what is stored.</summary>
    public static DateTime TruncateToMicroseconds(DateTimeOffset value)
    {
        var utc = value.UtcDateTime;
        return new DateTime(utc.Ticks - (utc.Ticks % 10), DateTimeKind.Utc);
    }

    public static string Timestamp(DateTime utc) =>
        DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToString("yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'", CultureInfo.InvariantCulture);

    private static string Digest(string?[] fields)
    {
        var sb = new StringBuilder();
        foreach (var field in fields)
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
}

/// <summary>One stored audit line, as the chain sees it.</summary>
public sealed record AuditLine(
    Guid TenantId, long Seq, DateTime OccurredAt, string Actor, string? OnBehalfOf, string CorrelationId, string Action, string Entity,
    string EntityId, string Data, string PrevHash, string Hash, short HashVersion, Guid? SessionId);

/// <summary>The chain head as stored (audit_chain_head): the last line's number and hash.</summary>
public sealed record AuditHead(long Seq, string Hash);

/// <summary>
/// Checks a tenant's audit chain from its lines and head. Pure: the migrator (owner connection) and the Audit module (the
/// application's own unit of work) read the lines their own way and call this, so both judge by the same rules.
/// </summary>
public static class AuditChainVerifier
{
    /// <summary>
    /// <paramref name="subject"/> is how findings name the tenant (its schema); <paramref name="lines"/> is every line of the
    /// schema's log in seq order, read in one snapshot with <paramref name="head"/>.
    /// </summary>
    public static IReadOnlyList<VerifyFinding> Verify(string subject, Guid tenantId, IEnumerable<AuditLine> lines, AuditHead? head)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var findings = new List<VerifyFinding>();
        var expectedPrev = AuditChain.Genesis;
        long expectedSeq = 1;
        short newestVersion = 1;
        foreach (var line in lines)
        {
            if (line.TenantId != tenantId)
            {
                findings.Add(new VerifyFinding("audit", $"{subject}#{line.Seq}", "line belongs to another tenant"));
                continue;
            }

            if (line.Seq != expectedSeq)
            {
                findings.Add(new VerifyFinding("audit", $"{subject}#{line.Seq}", $"sequence gap: expected {expectedSeq}"));
            }

            if (!string.Equals(line.PrevHash, expectedPrev, StringComparison.Ordinal))
            {
                findings.Add(new VerifyFinding("audit", $"{subject}#{line.Seq}", "prev_hash does not match the previous line"));
            }

            // Versions only go up: a version 1 line after a version 2 line escapes the session check (review finding 11).
            if (line.HashVersion < newestVersion)
            {
                findings.Add(new VerifyFinding("audit", $"{subject}#{line.Seq}", $"hash version {line.HashVersion} after version {newestVersion}: a line was written the old way"));
            }

            newestVersion = Math.Max(newestVersion, line.HashVersion);
            if (line.HashVersion is < 1 or > AuditChain.CurrentVersion)
            {
                findings.Add(new VerifyFinding("audit", $"{subject}#{line.Seq}", $"unknown hash version {line.HashVersion}"));
            }
            else if (!string.Equals(AuditChain.Hash(line), line.Hash, StringComparison.Ordinal))
            {
                findings.Add(new VerifyFinding("audit", $"{subject}#{line.Seq}", "hash does not match the line's content"));
            }

            expectedPrev = line.Hash;
            expectedSeq = line.Seq + 1;
        }

        if (head is null)
        {
            findings.Add(new VerifyFinding("audit", $"{subject}#head", "no chain head"));
        }
        else if (head.Seq != expectedSeq - 1 || !string.Equals(head.Hash, expectedPrev, StringComparison.Ordinal))
        {
            findings.Add(new VerifyFinding("audit", $"{subject}#head", $"chain head says line {head.Seq}, the log ends at line {expectedSeq - 1}"));
        }

        return findings;
    }
}
