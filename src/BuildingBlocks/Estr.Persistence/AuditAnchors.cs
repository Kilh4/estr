using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Estr.Persistence;

/// <summary>
/// A signed record, kept outside the database, that a tenant's audit chain stood at line <see cref="Seq"/> with hash
/// <see cref="Hash"/> at <see cref="AnchoredAt"/> (ADR-020). Whoever owns the database can rewrite the chain so that it agrees
/// with itself; they cannot make it agree with anchors they cannot reach or sign.
/// </summary>
public sealed record AuditAnchor(string Format, Guid TenantId, string TenantCode, long Seq, string Hash, DateTime AnchoredAt, string KeyId, string Signature);

/// <summary>An ECDSA P-256 key that signs anchors (private part) or checks them (public part only).</summary>
public sealed class AuditAnchorKey : IDisposable
{
    private readonly ECDsa key;

    private AuditAnchorKey(ECDsa key, bool canSign)
    {
        this.key = key;
        CanSign = canSign;
        KeyId = Convert.ToHexStringLower(SHA256.HashData(key.ExportSubjectPublicKeyInfo()))[..16];
    }

    public bool CanSign { get; }

    /// <summary>First 16 hex digits of SHA-256 of the public key: names the key in every anchor it signed.</summary>
    public string KeyId { get; }

    public static AuditAnchorKey Create() => new(ECDsa.Create(ECCurve.NamedCurves.nistP256), canSign: true);

    /// <summary>Reads a PEM file: a PKCS#8 private key (signs and checks) or a public key (checks only).</summary>
    public static AuditAnchorKey FromPemFile(string path)
    {
        var pem = File.ReadAllText(path);
        var ecdsa = ECDsa.Create();
        ecdsa.ImportFromPem(pem);
        return new AuditAnchorKey(ecdsa, pem.Contains("PRIVATE KEY", StringComparison.Ordinal));
    }

    public string ExportPrivatePem() => key.ExportPkcs8PrivateKeyPem();

    public string ExportPublicPem() => key.ExportSubjectPublicKeyInfoPem();

    public string Sign(string payload) =>
        CanSign
            ? Convert.ToBase64String(key.SignData(Encoding.UTF8.GetBytes(payload), HashAlgorithmName.SHA256))
            : throw new InvalidOperationException("This anchor key has no private part; it can only check anchors.");

    public bool Verify(string payload, string signature)
    {
        try
        {
            return key.VerifyData(Encoding.UTF8.GetBytes(payload), Convert.FromBase64String(signature), HashAlgorithmName.SHA256);
        }
        catch (Exception ex) when (ex is FormatException or ArgumentNullException or CryptographicException)
        {
            return false;
        }
    }

    public void Dispose() => key.Dispose();
}

public static class AuditAnchors
{
    public const string Format = "estr-audit-anchor/1";

    /// <summary>Exactly what is signed: the format, then each field on its own line.</summary>
    public static string Payload(string format, Guid tenantId, string tenantCode, long seq, string hash, DateTime anchoredAt) =>
        string.Join('\n', format, tenantId.ToString("D"), tenantCode, seq.ToString(CultureInfo.InvariantCulture), hash, AuditChain.Timestamp(anchoredAt)) + "\n";

    public static AuditAnchor Create(AuditAnchorKey key, TenantInfo tenant, AuditHead head, DateTime anchoredAt)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(tenant);
        ArgumentNullException.ThrowIfNull(head);
        var at = AuditChain.TruncateToMicroseconds(anchoredAt);
        var signature = key.Sign(Payload(Format, tenant.Id.Value, tenant.Code, head.Seq, head.Hash, at));
        return new AuditAnchor(Format, tenant.Id.Value, tenant.Code, head.Seq, head.Hash, at, key.KeyId, signature);
    }

    /// <summary>The anchors that verify with the key for this tenant (a forged or unreadable file never counts).</summary>
    public static IReadOnlyList<AuditAnchor> Verified(TenantInfo tenant, IEnumerable<(string File, AuditAnchor? Anchor)> anchors, AuditAnchorKey key)
    {
        ArgumentNullException.ThrowIfNull(tenant);
        ArgumentNullException.ThrowIfNull(anchors);
        ArgumentNullException.ThrowIfNull(key);
        return anchors.Where(a => a.Anchor is not null && IsSigned(tenant, a.Anchor, key)).Select(a => a.Anchor!).ToList();
    }

    private static bool IsSigned(TenantInfo tenant, AuditAnchor anchor, AuditAnchorKey key) =>
        anchor.Format == Format
        && anchor.TenantId == tenant.Id.Value
        && anchor.Hash is not null && anchor.TenantCode is not null && anchor.Signature is not null
        && string.Equals(anchor.KeyId, key.KeyId, StringComparison.Ordinal)
        && key.Verify(Payload(anchor.Format, anchor.TenantId, anchor.TenantCode, anchor.Seq, anchor.Hash, anchor.AnchoredAt), anchor.Signature);

    /// <summary>
    /// Compares the chain with every anchor of the tenant. An anchor that does not verify is a finding of its own; a valid
    /// one must name a line that still exists with the same hash. Run it after <see cref="AuditChainVerifier.Verify"/>.
    /// </summary>
    public static IReadOnlyList<VerifyFinding> Check(string subject, TenantInfo tenant, IReadOnlyList<AuditLine> lines, IEnumerable<(string File, AuditAnchor? Anchor)> anchors, AuditAnchorKey key)
    {
        ArgumentNullException.ThrowIfNull(tenant);
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(anchors);
        ArgumentNullException.ThrowIfNull(key);
        var bySeq = lines.Where(l => l.TenantId == tenant.Id.Value).GroupBy(l => l.Seq).ToDictionary(g => g.Key, g => g.First().Hash);
        var last = bySeq.Count == 0 ? 0 : bySeq.Keys.Max();
        var findings = new List<VerifyFinding>();
        foreach (var (file, anchor) in anchors)
        {
            if (anchor is null)
            {
                findings.Add(new VerifyFinding("anchor", $"{subject}:{file}", "unreadable anchor file"));
                continue;
            }

            if (!IsSigned(tenant, anchor, key))
            {
                findings.Add(new VerifyFinding("anchor", $"{subject}:{file}", "signature does not verify with the anchor key (forged, edited, or another key/tenant)"));
                continue;
            }

            var when = AuditChain.Timestamp(anchor.AnchoredAt);
            if (anchor.Seq > last)
            {
                findings.Add(new VerifyFinding("anchor", $"{subject}#{anchor.Seq}", $"anchored at line {anchor.Seq} on {when}, but the log now ends at line {last}: lines were removed"));
            }
            else if (!bySeq.TryGetValue(anchor.Seq, out var hash) || !string.Equals(hash, anchor.Hash, StringComparison.Ordinal))
            {
                findings.Add(new VerifyFinding("anchor", $"{subject}#{anchor.Seq}", $"line {anchor.Seq} differs from the anchor of {when}: the log was rewritten"));
            }
        }

        return findings;
    }
}

/// <summary>
/// Anchor files: <c>&lt;root&gt;/&lt;tenant code&gt;/&lt;seq, 12 digits&gt;-&lt;UTC time&gt;.json</c>. A file is created once and never
/// overwritten. In production the root lives on storage the database host cannot change (write-once bucket, another server).
/// </summary>
public sealed class AuditAnchorDirectory(string root)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public string Root { get; } = root;

    public async Task<string> WriteAsync(AuditAnchor anchor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(anchor);
        var folder = Path.Combine(Root, Identifiers.Name(anchor.TenantCode));
        Directory.CreateDirectory(folder);
        var name = $"{anchor.Seq.ToString("D12", CultureInfo.InvariantCulture)}-{anchor.AnchoredAt.ToString("yyyyMMdd'T'HHmmssffffff'Z'", CultureInfo.InvariantCulture)}.json";
        var path = Path.Combine(folder, name);
        await using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        await JsonSerializer.SerializeAsync(stream, anchor, Json, cancellationToken);
        return path;
    }

    /// <summary>Every anchor file of the tenant, oldest first; a file that does not parse comes back with a null anchor.</summary>
    public async Task<IReadOnlyList<(string File, AuditAnchor? Anchor)>> ReadAsync(string tenantCode, CancellationToken cancellationToken)
    {
        var folder = Path.Combine(Root, Identifiers.Name(tenantCode));
        if (!Directory.Exists(folder))
        {
            return [];
        }

        var list = new List<(string, AuditAnchor?)>();
        foreach (var path in Directory.GetFiles(folder, "*.json").Order(StringComparer.Ordinal))
        {
            AuditAnchor? anchor;
            try
            {
                await using var stream = File.OpenRead(path);
                anchor = await JsonSerializer.DeserializeAsync<AuditAnchor>(stream, Json, cancellationToken);
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
            {
                // One bad file is a finding, never a crash of the whole check (review finding 9a).
                anchor = null;
            }

            list.Add((Path.GetFileName(path), anchor));
        }

        return list;
    }
}
