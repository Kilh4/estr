using Estr.Kernel;
using Estr.Persistence;

namespace Estr.UnitTests;

/// <summary>The audit chain's hash formats, its verifier, and anchors outside the database (slice 11, ADR-020).</summary>
public sealed class AuditIntegrityTests
{
    private static readonly Guid TenantId = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly DateTime At = new DateTime(2026, 11, 17, 10, 0, 0, DateTimeKind.Utc).AddTicks(1_234_560);
    private static readonly TenantInfo Tenant = new(new TenantId(TenantId), "acme", "acme.estr.test", "t_acme", "منشأة");

    private static AuditLine Line(short version, Guid? session = null) =>
        new(TenantId, 1, At, "user:abc", null, "c1", "a.b", "e", "1", "{\"x\":\"عربي\"}", AuditChain.Genesis, string.Empty, version, session);

    /// <summary>Expected values computed by an independent Python script from the documented encoding (recorded 2026-11-17).</summary>
    [Fact]
    public void Both_hash_versions_match_the_documented_encoding()
    {
        Assert.Equal("1efc3677a6de67dfe6a41f78e10bd84ddd2addc386b5f91017902ac18d81b701", AuditChain.Hash(Line(1)));
        Assert.Equal("21925d63e89f62552098454d77e1423c30cf8ee0ea1f3a4deba8711a01c0298b", AuditChain.Hash(Line(2, Guid.Parse("00000000-0000-0000-0000-0000000000aa"))));
        Assert.Equal("09f8966557fa390a26a2ce66da84e97d45081f64937d8a91819b297398b74797", AuditChain.Hash(Line(2)));
        Assert.Equal(AuditChain.Hash(Line(1)), AuditChain.Hash(AuditChain.Genesis, TenantId, 1, At, "user:abc", null, "c1", "a.b", "e", "1", "{\"x\":\"عربي\"}"));
    }

    /// <summary>A chain of <paramref name="count"/> lines, each hashed and linked, and its head.</summary>
    private static (List<AuditLine> Lines, AuditHead Head) Chain(int count)
    {
        var lines = new List<AuditLine>();
        var prev = AuditChain.Genesis;
        for (var seq = 1; seq <= count; seq++)
        {
            var line = new AuditLine(TenantId, seq, At.AddMinutes(seq), "user:abc", null, "c" + seq, "x.y", "e", seq.ToString(System.Globalization.CultureInfo.InvariantCulture), "{}", prev, string.Empty, 2, Guid.NewGuid());
            line = line with { Hash = AuditChain.Hash(line) };
            lines.Add(line);
            prev = line.Hash;
        }

        return (lines, new AuditHead(count, prev));
    }

    [Fact]
    public void A_clean_chain_passes_and_each_kind_of_break_is_named()
    {
        var (lines, head) = Chain(5);
        Assert.Empty(AuditChainVerifier.Verify("t_acme", TenantId, lines, head));

        var edited = lines.Select(l => l.Seq == 3 ? l with { Data = "{\"x\":1}" } : l).ToList();
        Assert.Equal("t_acme#3", Assert.Single(AuditChainVerifier.Verify("t_acme", TenantId, edited, head)).Subject);

        var gap = lines.Where(l => l.Seq != 3).ToList();
        var gapFindings = AuditChainVerifier.Verify("t_acme", TenantId, gap, head);
        Assert.Contains(gapFindings, f => f.Problem.StartsWith("sequence gap", StringComparison.Ordinal));
        Assert.Contains(gapFindings, f => f.Problem.StartsWith("prev_hash", StringComparison.Ordinal));

        var tail = lines.Take(4).ToList();
        Assert.Equal("t_acme#head", Assert.Single(AuditChainVerifier.Verify("t_acme", TenantId, tail, head)).Subject);
        Assert.Equal("no chain head", Assert.Single(AuditChainVerifier.Verify("t_acme", TenantId, lines, null)).Problem);

        var reSessioned = lines.Select(l => l.Seq == 2 ? l with { SessionId = Guid.NewGuid() } : l).ToList();
        Assert.Contains("content", Assert.Single(AuditChainVerifier.Verify("t_acme", TenantId, reSessioned, head)).Problem, StringComparison.Ordinal);
    }

    [Fact]
    public void A_consistent_rewrite_fools_the_chain_but_not_the_anchor()
    {
        using var key = AuditAnchorKey.Create();
        var (lines, head) = Chain(6);
        var anchor = AuditAnchors.Create(key, Tenant, head, At.AddHours(1));
        Assert.Empty(AuditAnchors.Check("t_acme", Tenant, lines, [("a.json", anchor)], key));

        // The owner edits line 2 and recomputes every hash after it: the chain agrees with itself again.
        var rewritten = new List<AuditLine>();
        var prev = AuditChain.Genesis;
        foreach (var l in lines)
        {
            var changed = (l.Seq == 2 ? l with { Data = "{\"amount\":\"1.00\"}" } : l) with { PrevHash = prev };
            changed = changed with { Hash = AuditChain.Hash(changed) };
            rewritten.Add(changed);
            prev = changed.Hash;
        }

        Assert.Empty(AuditChainVerifier.Verify("t_acme", TenantId, rewritten, new AuditHead(6, prev)));
        var finding = Assert.Single(AuditAnchors.Check("t_acme", Tenant, rewritten, [("a.json", anchor)], key));
        Assert.Contains("rewritten", finding.Problem, StringComparison.Ordinal);
    }

    [Fact]
    public void Removed_lines_forged_anchors_other_keys_and_unreadable_files_are_each_reported()
    {
        using var key = AuditAnchorKey.Create();
        using var other = AuditAnchorKey.Create();
        var (lines, head) = Chain(6);
        var anchor = AuditAnchors.Create(key, Tenant, head, At);

        Assert.Contains("removed", Assert.Single(AuditAnchors.Check("t_acme", Tenant, lines.Take(4).ToList(), [("a.json", anchor)], key)).Problem, StringComparison.Ordinal);
        Assert.Contains("signature", Assert.Single(AuditAnchors.Check("t_acme", Tenant, lines, [("a.json", anchor with { Seq = 5, Hash = lines[4].Hash })], key)).Problem, StringComparison.Ordinal);
        Assert.Contains("signature", Assert.Single(AuditAnchors.Check("t_acme", Tenant, lines, [("a.json", AuditAnchors.Create(other, Tenant, head, At))], key)).Problem, StringComparison.Ordinal);
        Assert.Equal("unreadable anchor file", Assert.Single(AuditAnchors.Check("t_acme", Tenant, lines, [("bad.json", null)], key)).Problem);

        var otherTenant = Tenant with { Id = new TenantId(Guid.NewGuid()) };
        Assert.Contains("signature", Assert.Single(AuditAnchors.Check("t_acme", otherTenant, lines.Select(l => l with { TenantId = otherTenant.Id.Value }).ToList(), [("a.json", anchor)], key)).Problem, StringComparison.Ordinal);
    }

    [Fact]
    public void A_version_1_line_after_a_version_2_line_is_reported()
    {
        var (lines, head) = Chain(3);
        var downgraded = new AuditLine(TenantId, 4, At.AddMinutes(4), "user:abc", null, "c4", "x.y", "e", "4", "{}", head.Hash, string.Empty, 1, null);
        downgraded = downgraded with { Hash = AuditChain.Hash(downgraded) };
        var findings = AuditChainVerifier.Verify("t_acme", TenantId, [.. lines, downgraded], new AuditHead(4, downgraded.Hash));
        Assert.Contains("version 1 after version 2", Assert.Single(findings).Problem, StringComparison.Ordinal);
    }

    [Fact]
    public void A_crafted_anchor_with_missing_fields_is_a_finding_not_a_crash()
    {
        using var key = AuditAnchorKey.Create();
        var (lines, head) = Chain(2);
        var anchor = AuditAnchors.Create(key, Tenant, head, At);
        var crafted = anchor with { Signature = null! };
        Assert.Contains("signature", Assert.Single(AuditAnchors.Check("t_acme", Tenant, lines, [("x.json", crafted)], key)).Problem, StringComparison.Ordinal);
        Assert.Empty(AuditAnchors.Verified(Tenant, [("x.json", crafted), ("y.json", anchor with { Hash = null! })], key));
        Assert.Single(AuditAnchors.Verified(Tenant, [("a.json", anchor)], key));
    }

    [Fact]
    public async Task Anchor_files_are_written_once_read_back_and_checked_with_the_public_key_alone()
    {
        var root = Path.Combine(Path.GetTempPath(), "estr-anchors-" + Guid.NewGuid().ToString("N"));
        var pubFile = Path.Combine(root, "key.pub.pem");
        try
        {
            using var key = AuditAnchorKey.Create();
            Directory.CreateDirectory(root);
            await File.WriteAllTextAsync(pubFile, key.ExportPublicPem(), TestContext.Current.CancellationToken);
            var (lines, head) = Chain(3);
            var directory = new AuditAnchorDirectory(root);
            var anchor = AuditAnchors.Create(key, Tenant, head, At);
            await directory.WriteAsync(anchor, TestContext.Current.CancellationToken);
            await Assert.ThrowsAsync<IOException>(() => directory.WriteAsync(anchor, TestContext.Current.CancellationToken));

            var read = await directory.ReadAsync("acme", TestContext.Current.CancellationToken);
            Assert.Equal(anchor, Assert.Single(read).Anchor);
            using var publicOnly = AuditAnchorKey.FromPemFile(pubFile);
            Assert.False(publicOnly.CanSign);
            Assert.Equal(key.KeyId, publicOnly.KeyId);
            Assert.Empty(AuditAnchors.Check("t_acme", Tenant, lines, read, publicOnly));
            Assert.Throws<InvalidOperationException>(() => publicOnly.Sign("x"));
            await Assert.ThrowsAsync<ArgumentException>(() => directory.WriteAsync(anchor with { TenantCode = "../etc" }, TestContext.Current.CancellationToken));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
