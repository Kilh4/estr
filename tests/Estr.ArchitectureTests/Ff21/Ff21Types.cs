using System.Globalization;
using System.Text.RegularExpressions;

namespace Estr.ArchitectureTests.Ff21;

internal enum TypeKind
{
    Numeric,
    Float,
    Money,
    Integer,
    MoneyAmount,
    NonNumeric,
    Domain,
    Unreadable,
}

/// <summary>The leading type of a column, attribute, cast or domain, normalised ("numeric(19,4)", "double precision", "money_amount").</summary>
internal sealed partial record SqlType(TypeKind Kind, string Text, int? Scale, bool HasModifier)
{
    private static readonly HashSet<string> NonNumericTypes = new(StringComparer.Ordinal)
    {
        "text", "varchar", "character varying", "char", "character", "uuid", "boolean", "bool", "date", "time", "timestamp", "timestamptz",
        "interval", "jsonb", "json", "bytea", "inet", "cidr", "tsvector", "daterange", "tstzrange", "tsrange", "int4range", "int8range", "xml",
    };

    private static readonly HashSet<string> IntegerTypes = new(StringComparer.Ordinal)
    {
        "smallint", "integer", "int", "bigint", "int2", "int4", "int8", "serial", "bigserial", "smallserial", "serial2", "serial4", "serial8",
    };

    public static SqlType Parse(string definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var text = Spaces().Replace(definition.Trim().ToLowerInvariant(), " ");
        text = Qualifier().Replace(text, string.Empty);
        if (FloatType().Match(text) is { Success: true } f)
        {
            return new SqlType(TypeKind.Float, f.Value.Trim(), null, false);
        }

        if (NumericType().Match(text) is { Success: true } n)
        {
            var scale = n.Groups["p"].Success ? int.Parse(n.Groups["s"].Success ? n.Groups["s"].Value : "0", CultureInfo.InvariantCulture) : (int?)null;
            return new SqlType(TypeKind.Numeric, Spaces().Replace(n.Value, string.Empty), scale, n.Groups["p"].Success);
        }

        var word = TypeWord().Match(text).Value;
        var kind = word switch
        {
            "" => TypeKind.Unreadable,
            "money" => TypeKind.Money,
            "money_amount" => TypeKind.MoneyAmount,
            _ when IntegerTypes.Contains(word) => TypeKind.Integer,
            _ when NonNumericTypes.Contains(word) || NonNumericTypes.Contains(string.Join(' ', text.Split(' ').Take(2))) => TypeKind.NonNumeric,
            _ => TypeKind.Domain,
        };
        return new SqlType(kind, word.Length == 0 ? text : word, null, false);
    }

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex Spaces();

    // Any schema qualifier: pg_catalog.numeric, public.money_amount, tenant.money_amount.
    [GeneratedRegex(@"^\w+\s*\.\s*", RegexOptions.CultureInvariant)]
    private static partial Regex Qualifier();

    [GeneratedRegex(@"^(?:double\s+precision|real|float[48]?(?:\s*\(\s*\d+\s*\))?)(?![\w])", RegexOptions.CultureInvariant)]
    private static partial Regex FloatType();

    [GeneratedRegex(@"^(?:numeric|decimal|dec)(?![\w])(?:\s*\(\s*(?<p>\d+)\s*(?:,\s*(?<s>-?\d+)\s*)?\))?", RegexOptions.CultureInvariant)]
    private static partial Regex NumericType();

    [GeneratedRegex(@"^\w+", RegexOptions.CultureInvariant)]
    private static partial Regex TypeWord();
}

/// <summary>
/// What the migrations read so far declare: for every table (and composite type), its columns and their types. Replayed over
/// every earlier migration, so a column added to an old table is paired with that table's currency column, and a rename sees the
/// renamed column's type.
/// </summary>
internal sealed class SchemaModel
{
    private readonly Dictionary<string, Dictionary<string, SqlType>> tables = new(StringComparer.Ordinal);

    private readonly Dictionary<string, HashSet<string>> parents = new(StringComparer.Ordinal);

    // User types (ranges, multiranges, domains) whose element is binary floating point, money, or numeric with a scale: the reason.
    private readonly Dictionary<string, string> forbiddenTypes = new(StringComparer.Ordinal);

    /// <summary>A foreign key from <paramref name="table"/> to <paramref name="parent"/>: the child is paired with the parent's currency.</summary>
    public void AddParent(string table, string parent)
    {
        if (!parents.TryGetValue(table, out var set))
        {
            parents[table] = set = new HashSet<string>(StringComparer.Ordinal);
        }

        set.Add(parent);
    }

    public void Forbid(string type, string reason) => forbiddenTypes[type] = reason;

    public string? ForbiddenReason(string type) => forbiddenTypes.GetValueOrDefault(type);

    public bool Knows(string table) => tables.ContainsKey(table);

    public IReadOnlyDictionary<string, SqlType> Columns(string table) =>
        tables.TryGetValue(table, out var columns) ? columns : new Dictionary<string, SqlType>(StringComparer.Ordinal);

    public void Set(string table, string column, SqlType type) => Table(table)[column] = type;

    public SqlType? TypeOf(string table, string column) => tables.TryGetValue(table, out var c) && c.TryGetValue(column, out var t) ? t : null;

    public void Drop(string table, string column) => Table(table).Remove(column);

    public void DropTable(string table) => tables.Remove(table);

    public void RenameTable(string from, string to)
    {
        tables[to] = Table(from);
        tables.Remove(from);
        if (parents.Remove(from, out var p))
        {
            parents[to] = p;
        }

        foreach (var set in parents.Values.Where(set => set.Remove(from)))
        {
            set.Add(to);
        }
    }

    public void RenameColumn(string table, string from, string to)
    {
        var columns = Table(table);
        if (columns.Remove(from, out var type))
        {
            columns[to] = type;
        }
    }

    /// <summary>A currency column on the table, or on any table it reaches through its foreign keys (its row chain).</summary>
    public bool HasCurrency(string table) => HasCurrency(table, new HashSet<string>(StringComparer.Ordinal));

    private bool HasCurrency(string table, HashSet<string> seen) =>
        seen.Add(table)
        && ((tables.TryGetValue(table, out var c) && c.Keys.Any(k => k == "currency" || k.EndsWith("_currency", StringComparison.Ordinal)))
            || (parents.TryGetValue(table, out var p) && p.Any(parent => HasCurrency(parent, seen))));

    public SchemaModel Clone()
    {
        var copy = new SchemaModel();
        foreach (var (table, columns) in tables)
        {
            foreach (var (column, type) in columns)
            {
                copy.Set(table, column, type);
            }
        }

        foreach (var (table, set) in parents)
        {
            foreach (var parent in set)
            {
                copy.AddParent(table, parent);
            }
        }

        foreach (var (type, reason) in forbiddenTypes)
        {
            copy.Forbid(type, reason);
        }

        return copy;
    }

    private Dictionary<string, SqlType> Table(string table)
    {
        if (!tables.TryGetValue(table, out var columns))
        {
            tables[table] = columns = new Dictionary<string, SqlType>(StringComparer.Ordinal);
        }

        return columns;
    }
}

/// <summary>Which names are money (ADR-039, FF-21). The final word decides; a money word inside a run-together word counts too.</summary>
internal static class MoneyNames
{
    private static readonly HashSet<string> MoneyWords = new(StringComparer.Ordinal)
    {
        "amount", "amounts", "amt", "total", "totals", "subtotal", "balance", "balances", "cost", "costs", "fee", "fees", "tax", "vat",
        "discount", "net", "gross", "debit", "credit", "paid", "due", "retention", "advance", "payment", "payments", "value", "charge",
        "charges", "price", "salary", "salaries", "wage", "wages", "revenue", "budget", "rent", "income", "expense", "expenses", "payable",
        "receivable", "deposit", "refund", "penalty", "allowance", "bonus", "commission", "premium", "cash", "sum", "sums", "outstanding",
        "owed", "owing", "retainage", "extension", "arrears",

        // Money held as an integer of minor units (N5): halalas, cents, fils, piastres; "minor units" is read as two words below.
        "halala", "halalas", "cent", "cents", "fils", "piastre", "piastres", "piaster", "piasters", "qirsh", "qurush",
    };

    // Found inside a run-together word (netamount, monthlyrevenue). Short words (net, tax, rent, fee…) are left out on purpose:
    // network, taxonomy, parent and coffee are not money.
    private static readonly string[] MoneyStems =
    [
        "amount", "total", "balance", "price", "salar", "wage", "revenue", "budget", "payment", "income", "expense", "payable", "receivable",
        "deposit", "refund", "penalt", "allowance", "commission", "discount", "retention", "debit", "credit", "cost", "outstanding", "retainage",
        "halalas",
    ];

    private static readonly HashSet<string> NonMoneyFinalWords = new(StringComparer.Ordinal)
    {
        "quantity", "qty", "rate", "percent", "percentage", "pct", "ratio", "factor", "hours", "days", "count", "weight", "length", "area",
        "volume", "id", "no", "number", "code", "version", "seq", "status", "year", "month", "period", "date", "at", "by", "kind", "type",
        "name", "note", "text", "ref", "reference", "currency", "scale",

        // Units of measure: a weight or a length in a priced line is not money.
        "kg", "g", "ton", "tons", "tonnes", "km", "m", "cm", "mm", "m2", "m3", "sqm", "liters", "litres", "l", "units", "pieces", "pcs",
    };

    // A run-together final word ending in one of these is not money either (rentaldays, totalcount, taxrate).
    private static readonly string[] NonMoneyEndings = ["quantity", "rate", "percent", "percentage", "ratio", "factor", "hours", "days", "count", "weight", "version", "status", "currency", "scale"];

    public static string[] Words(string name)
    {
        var words = name.ToLowerInvariant().Split('_', StringSplitOptions.RemoveEmptyEntries);
        return words.Length == 0 ? [name.ToLowerInvariant()] : words;
    }

    public static bool IsMoney(string name)
    {
        var words = Words(name);
        if (IsMinorUnits(words))
        {
            return true;
        }

        var last = words[^1];
        if (IsNonMoneyFinal(last))
        {
            return false;
        }

        return IsMoneyWord(last) || words.Any(IsMoneyWord);
    }

    /// <summary>"minor_units" (or "…_minor_unit…"): money counted in the currency's smallest unit.</summary>
    private static bool IsMinorUnits(string[] words) =>
        words.Zip(words.Skip(1)).Any(p => p.First == "minor" && p.Second is "unit" or "units");

    public static bool IsNonMoneyFinal(string word) =>
        NonMoneyFinalWords.Contains(word) || NonMoneyEndings.Any(e => word.Length > e.Length && word.EndsWith(e, StringComparison.Ordinal));

    private static bool IsMoneyWord(string word) => MoneyWords.Contains(word) || MoneyStems.Any(s => word.Contains(s, StringComparison.Ordinal));
}
