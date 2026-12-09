using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Estr.IntegrationTests;

/// <summary>What a site tells the centre about one operation (estr-sync-integrity §2). created_at is the site clock, display only.</summary>
public sealed record SyncOperation(
    Guid OperationId,
    string SiteId,
    long Seq,
    string Kind,
    Guid RecordId,
    string PayloadJson,
    Guid[] DependsOn,
    string DependencyCheck,
    string MergePolicy,
    int SchemaVersion,
    DateTimeOffset CreatedAt)
{
    /// <summary>
    /// SHA-256 over canonical bytes of everything the centre acts on (not created_at, which is display only). Every field is written as a
    /// 4-byte big-endian length followed by its bytes, and the dependency list as a count followed by 16-byte ids, so no two different
    /// operations can produce the same input by moving a separator between fields. A re-send with another body is not a duplicate.
    /// </summary>
    public string Fingerprint()
    {
        using var buffer = new MemoryStream();
        Field(buffer, OperationId.ToByteArray(bigEndian: true));
        Field(buffer, Encoding.UTF8.GetBytes(SiteId));
        Field(buffer, Int64(Seq));
        Field(buffer, Encoding.UTF8.GetBytes(Kind));
        Field(buffer, RecordId.ToByteArray(bigEndian: true));
        Field(buffer, Encoding.UTF8.GetBytes(PayloadJson));
        Field(buffer, Int64(DependsOn.Length));
        foreach (var d in DependsOn)
        {
            Field(buffer, d.ToByteArray(bigEndian: true));
        }

        Field(buffer, Encoding.UTF8.GetBytes(DependencyCheck));
        Field(buffer, Encoding.UTF8.GetBytes(MergePolicy));
        Field(buffer, Int64(SchemaVersion));
        return Convert.ToHexStringLower(SHA256.HashData(buffer.ToArray()));
    }

    private static byte[] Int64(long v)
    {
        var b = new byte[8];
        BinaryPrimitives.WriteInt64BigEndian(b, v);
        return b;
    }

    private static void Field(MemoryStream s, byte[] bytes)
    {
        Span<byte> len = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(len, bytes.Length);
        s.Write(len);
        s.Write(bytes);
    }
}

/// <summary>
/// Final or interim verdict of the centre, as sent back to the site. Scope "operation" is the verdict on the stored operation; scope "delivery"
/// is a refusal of one delivered message that never entered the inbox (seq_reused, idempotency_key_reused, operation_id_conflict).
/// Correction carries the centre's corrected balance for a compensated stock issue, so the site can reconcile its local cache.
/// </summary>
public sealed record CentreResult(
    Guid MessageId, Guid OperationId, string SiteId, string Outcome, string? ReasonCode, string? Reason, string? Link, long? CommittedSeq,
    string Scope = CentreResult.OperationScope, string? CorrectionJson = null)
{
    public const string Committed = "committed";
    public const string Rejected = "rejected";
    public const string Compensated = "compensated";
    public const string Parked = "parked";
    public const string OperationScope = "operation";
    public const string DeliveryScope = "delivery";
}

public enum CheckState
{
    Ok,
    Wait,
    FailTransient,
    FailPermanent,
}

/// <summary>
/// The shape of one write an effect makes, derived from its SQL by <see cref="EffectWriter.Classify"/>. A money kind may only append facts and
/// add deltas; an absolute set cannot be registered for any kind.
/// </summary>
public enum EffectShape
{
    AppendFact,
    AdditiveDelta,
    AbsoluteSet,
    OwnedDocumentEdit,
}

/// <summary>Answer of a registered dependency_check. Wait = something the op needs has not arrived yet.</summary>
public sealed record CheckResult(CheckState State, string? Code = null, string? Message = null)
{
    public static readonly CheckResult Pass = new(CheckState.Ok);
}

/// <summary>
/// A registered operation kind: the centre, not the site, fixes which check runs, which merge policy applies, and whether a parked operation
/// of this kind holds back the later seqs of its site (holds_site_order). The shape of its effect is not a label here: it is read from the
/// effect implementation (<see cref="SyncSpikeEffects"/>).
/// </summary>
public sealed record OperationKind(string Kind, string DependencyCheck, string MergePolicy, bool Money, bool HoldsSiteOrder);

public static class SyncSpikeRegistry
{
    public const int CurrentSchemaVersion = 3;
    public const int OldestSupportedSchemaVersion = CurrentSchemaVersion - 2;

    public const string Accept = "accept";
    public const string Park = "park";
    public const string Reject = "reject";
    public const string Compensate = "compensate";

    // declared before Kinds: static fields initialise in text order and Build reads it
    private static readonly IReadOnlySet<EffectShape> MoneyShapes = new HashSet<EffectShape> { EffectShape.AppendFact, EffectShape.AdditiveDelta };

    public static readonly IReadOnlyDictionary<string, OperationKind> Kinds = Build(
    [
        // append-only facts: nothing to check, so accept can never meet a failed check
        new("time.entry", "none", Accept, false, false),
        new("transfer.dispatch", "none", Accept, false, false),

        // reversible: the centre books the physical fact and corrects the book (compensation)
        new("stock.issue", "stock_non_negative", Compensate, false, false),

        // money against a hard limit: checked at the centre under a locked row, refused with a reason
        new("commitment.add", "budget_available", Reject, true, false),

        // irreversible: never final locally, strict at the centre
        new("bank.payment", "period_open", Reject, true, false),

        // waits for another site's operation; later ops of the site that need the receipt name it in depends_on, so it does not stall the site
        new("transfer.receive", "depends_committed", Park, false, false),

        // waits for a signed authority to be valid again, refused above its limit; what the site does next may rest on it, so it holds the site's order
        new("approval.apply", "authority_valid", Park, true, true),

        // single owner per record
        new("doc.edit", "owner_is_site", Reject, false, false),
    ]);

    public static OperationKind Get(string kind) =>
        Kinds.TryGetValue(kind, out var k) ? k : throw new InvalidOperationException($"operation kind '{kind}' is not registered");

    /// <summary>Builds a registry and refuses one that breaks a rule. The rules make an unsafe money kind impossible to register, not just unused.</summary>
    public static IReadOnlyDictionary<string, OperationKind> Build(IEnumerable<OperationKind> kinds, IReadOnlyDictionary<string, EffectDefinition>? effects = null)
    {
        var list = kinds.ToList();
        var violations = Violations(list, effects ?? SyncSpikeEffects.All);
        if (violations.Count > 0)
        {
            throw new InvalidOperationException("invalid operation registry: " + string.Join("; ", violations));
        }

        return list.ToDictionary(k => k.Kind, StringComparer.Ordinal);
    }

    /// <summary>Every rule a registered kind breaks, as text. Empty = valid. Effect shapes come from the effect implementations.</summary>
    public static IReadOnlyList<string> Violations(IEnumerable<OperationKind> kinds, IReadOnlyDictionary<string, EffectDefinition> effects)
    {
        var v = new List<string>();
        foreach (var k in kinds)
        {
            if (!effects.TryGetValue(k.Kind, out var effect))
            {
                v.Add($"{k.Kind}: no effect implementation");
                continue;
            }

            var shapes = string.Join(",", effect.Shapes.Order());
            if (k.Money && k.MergePolicy == Accept)
            {
                v.Add($"{k.Kind}: money kind with merge_policy accept");
            }

            if (k.Money && !effect.Shapes.IsSubsetOf(MoneyShapes))
            {
                v.Add($"{k.Kind}: money kind whose effect writes {shapes} (money may only append facts or add deltas, never set)");
            }

            if (effect.Shapes.Contains(EffectShape.AbsoluteSet))
            {
                v.Add($"{k.Kind}: absolute set effect is not registrable");
            }

            if (k.MergePolicy == Accept && k.DependencyCheck != "none")
            {
                v.Add($"{k.Kind}: accept with a dependency_check (accept must never meet a failed check)");
            }
        }

        return v;
    }
}
