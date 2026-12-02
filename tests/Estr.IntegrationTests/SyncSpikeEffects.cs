using System.Text.Json;
using System.Text.RegularExpressions;

namespace Estr.IntegrationTests;

/// <summary>What an effect gives back to the verdict: a link (an exception item) and a correction for the site, both optional.</summary>
public sealed record EffectResult(string? Link, string? Correction)
{
    public static readonly EffectResult None = new(null, null);
}

/// <summary>Everything an effect may touch: the operation, its payload, whether it compensates, the clock, and a writer that checks every statement.</summary>
public sealed record EffectContext(SyncOperation Op, JsonElement Payload, bool Compensating, DateTimeOffset Now, EffectWriter Db);

/// <summary>
/// One effect implementation and, beside it, the shapes of the writes it makes. The registry reads the shapes from here (not from a label on the
/// kind), and <see cref="EffectWriter"/> refuses at run time any statement whose shape the effect did not declare.
/// </summary>
public sealed record EffectDefinition(string Kind, IReadOnlySet<EffectShape> Shapes, Func<EffectContext, Task<EffectResult>> Apply);

/// <summary>
/// The only way an effect writes. Each statement is classified by what its SQL does: INSERT = AppendFact; UPDATE of one column to itself plus or
/// minus an amount = AdditiveDelta; UPDATE of record_owner = OwnedDocumentEdit; any other UPDATE, or a DELETE, MERGE or upsert = AbsoluteSet.
/// A statement of a shape the effect did not declare throws before it runs.
/// </summary>
public sealed partial class EffectWriter(
    string kind,
    IReadOnlySet<EffectShape> declared,
    Func<string, (string Name, object? Value)[], Task<int>> exec,
    Func<string, (string Name, object? Value)[], Task<object?>> scalar)
{
    private readonly HashSet<EffectShape> used = [];

    /// <summary>The shapes this writer has actually written so far.</summary>
    public IReadOnlySet<EffectShape> Used => used;

    public async Task<int> WriteAsync(string sql, params (string Name, object? Value)[] args)
    {
        Admit(sql);
        return await exec(sql, args);
    }

    /// <summary>A write with RETURNING; same shape rules as <see cref="WriteAsync"/>.</summary>
    public async Task<object?> WriteScalarAsync(string sql, params (string Name, object? Value)[] args)
    {
        Admit(sql);
        return await scalar(sql, args);
    }

    /// <summary>A read (SELECT only; FOR UPDATE allowed). Reads have no shape.</summary>
    public async Task<object?> ReadAsync(string sql, params (string Name, object? Value)[] args)
    {
        OneStatement(sql);
        if (!sql.TrimStart().StartsWith("SELECT ", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"effect '{kind}': ReadAsync accepts only a SELECT: {sql}");
        }

        return await scalar(sql, args);
    }

    public static EffectShape Classify(string sql)
    {
        var s = Spaces().Replace(OneStatement(sql), " ");
        if (Upsert().IsMatch(s) || s.StartsWith("DELETE ", StringComparison.OrdinalIgnoreCase) || s.StartsWith("MERGE ", StringComparison.OrdinalIgnoreCase))
        {
            return EffectShape.AbsoluteSet;
        }

        if (s.StartsWith("INSERT INTO ", StringComparison.OrdinalIgnoreCase))
        {
            return EffectShape.AppendFact;
        }

        if (s.StartsWith("UPDATE record_owner ", StringComparison.OrdinalIgnoreCase))
        {
            return EffectShape.OwnedDocumentEdit;
        }

        if (s.StartsWith("UPDATE ", StringComparison.OrdinalIgnoreCase))
        {
            return Delta().IsMatch(s) ? EffectShape.AdditiveDelta : EffectShape.AbsoluteSet;
        }

        throw new InvalidOperationException($"not a write statement: {sql}");
    }

    /// <summary>
    /// The statement without one optional trailing ';'. A further ';' would let a second statement run under the first one's shape, and a
    /// comment could hide one, so both are refused. Effects pass values as parameters, so no literal needs a ';' or a comment marker.
    /// </summary>
    private static string OneStatement(string sql)
    {
        ArgumentNullException.ThrowIfNull(sql);
        var s = sql.Trim();
        if (s.EndsWith(';'))
        {
            s = s[..^1].TrimEnd();
        }

        if (s.Contains(';', StringComparison.Ordinal) || s.Contains("--", StringComparison.Ordinal) || s.Contains("/*", StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"effect SQL must be one statement, without ';' inside or comments: {sql}");
        }

        return s;
    }

    private void Admit(string sql)
    {
        var shape = Classify(sql);
        if (!declared.Contains(shape))
        {
            throw new InvalidOperationException(
                $"effect '{kind}' wrote a {shape} it does not declare (declared: {string.Join(",", declared.Order())}): {sql}");
        }

        used.Add(shape);
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"\bON CONFLICT\b.*\bDO UPDATE\b", RegexOptions.IgnoreCase)]
    private static partial Regex Upsert();

    // UPDATE t SET c = c (+|-) @p [(+|-) @p ...] WHERE ...: one column, only parameters added or subtracted (so not "c = c - c + @x")
    [GeneratedRegex(@"^UPDATE (\w+) SET (\w+) = \2( [-+] @\w+)+ WHERE [^,]+?( RETURNING \w+)?$", RegexOptions.IgnoreCase)]
    private static partial Regex Delta();
}

/// <summary>The effect of every registered kind, each with its shapes declared in exactly one place.</summary>
public static class SyncSpikeEffects
{
    private static readonly IReadOnlySet<EffectShape> Facts = new HashSet<EffectShape> { EffectShape.AppendFact };
    private static readonly IReadOnlySet<EffectShape> FactsAndDeltas = new HashSet<EffectShape> { EffectShape.AppendFact, EffectShape.AdditiveDelta };
    private static readonly IReadOnlySet<EffectShape> FactsAndOwnedEdit = new HashSet<EffectShape> { EffectShape.AppendFact, EffectShape.OwnedDocumentEdit };

    public static readonly IReadOnlyDictionary<string, EffectDefinition> All = new EffectDefinition[]
    {
        new("time.entry", Facts, c => Fact(c, "INSERT INTO time_entry VALUES (@o, @s, @h)", ("h", Dec(c, "hours")))),
        new("transfer.dispatch", Facts, c => Fact(c, "INSERT INTO transfer VALUES (@o, @s, @i, @q)", ("i", Str(c, "item")), ("q", Dec(c, "qty")))),
        new("transfer.receive", Facts, c => Fact(c, "INSERT INTO transfer_receipt VALUES (@o, @d, @s)", ("d", c.Op.DependsOn[0]))),
        new("bank.payment", Facts, c => Fact(c, "INSERT INTO payment VALUES (@o, @s, @p, @a)", ("p", Str(c, "period")), ("a", Dec(c, "amount")))),
        new("approval.apply", Facts, c => Fact(c, "INSERT INTO approval VALUES (@o, @s, @a)", ("a", Dec(c, "amount")))),
        new("commitment.add", FactsAndDeltas, CommitAsync),
        new("stock.issue", FactsAndDeltas, IssueStockAsync),
        new("doc.edit", FactsAndOwnedEdit, EditDocAsync),
    }.ToDictionary(e => e.Kind, StringComparer.Ordinal);

    public static EffectDefinition Get(string kind) =>
        All.TryGetValue(kind, out var e) ? e : throw new InvalidOperationException($"no effect implemented for '{kind}'");

    private static async Task<EffectResult> Fact(EffectContext c, string sql, params (string Name, object? Value)[] extra)
    {
        await c.Db.WriteAsync(sql, [("o", c.Op.OperationId), ("s", c.Op.SiteId), .. extra]);
        return EffectResult.None;
    }

    private static async Task<EffectResult> CommitAsync(EffectContext c)
    {
        var amount = Dec(c, "amount");
        await c.Db.WriteAsync("INSERT INTO commitment VALUES (@o, @r, @s, @a)", ("o", c.Op.OperationId), ("r", c.Op.RecordId), ("s", c.Op.SiteId), ("a", amount));
        await c.Db.WriteAsync("UPDATE budget_line SET committed = committed + @a WHERE record_id = @r", ("a", amount), ("r", c.Op.RecordId));
        return EffectResult.None;
    }

    private static async Task<EffectResult> EditDocAsync(EffectContext c)
    {
        var body = Str(c, "body");
        await c.Db.WriteAsync("INSERT INTO doc_edit VALUES (@o, @r, @b)", ("o", c.Op.OperationId), ("r", c.Op.RecordId), ("b", body));
        await c.Db.WriteAsync("UPDATE record_owner SET version = version + 1, body = @b WHERE record_id = @r", ("b", body), ("r", c.Op.RecordId));
        return EffectResult.None;
    }

    /// <summary>The issue is always booked; when compensating, an adjustment move covers the shortfall and an exception goes to the storekeeper.</summary>
    private static async Task<EffectResult> IssueStockAsync(EffectContext c)
    {
        var (item, qty) = (Str(c, "item"), Dec(c, "qty"));
        var balance = (decimal)(await c.Db.ReadAsync("SELECT qty FROM stock_balance WHERE item = @i FOR UPDATE", ("i", item)))!;
        await Move(c, item, -qty, "issue");
        var shortfall = c.Compensating ? qty - balance : 0m;
        if (c.Compensating)
        {
            await Move(c, item, shortfall, "adjustment");
        }

        var after = (decimal)(await c.Db.WriteScalarAsync("UPDATE stock_balance SET qty = qty - @q + @sf WHERE item = @i RETURNING qty", ("q", qty), ("sf", shortfall), ("i", item)))!;
        if (!c.Compensating)
        {
            return EffectResult.None;
        }

        var ex = (long)(await c.Db.WriteScalarAsync(
            "INSERT INTO exception_item (operation_id, site_id, kind, reason, owner_role, raised_at) VALUES (@o, @si, 'stock_negative', @r, 'storekeeper', @t) RETURNING id",
            ("o", c.Op.OperationId), ("si", c.Op.SiteId), ("r", SyncSpikeMessages.For("stock_negative")), ("t", c.Now)))!;
        return new EffectResult($"exception/{ex}", JsonSerializer.Serialize(new { item, balance = after, adjustment = shortfall }));
    }

    private static Task<int> Move(EffectContext c, string item, decimal qty, string kind) =>
        c.Db.WriteAsync("INSERT INTO stock_move (operation_id, item, site_id, qty, kind) VALUES (@o, @i, @s, @q, @k)",
            ("o", c.Op.OperationId), ("i", item), ("s", c.Op.SiteId), ("q", qty), ("k", kind));

    private static decimal Dec(EffectContext c, string name) => c.Payload.GetProperty(name).GetDecimal();

    private static string Str(EffectContext c, string name) => c.Payload.GetProperty(name).GetString()!;
}
