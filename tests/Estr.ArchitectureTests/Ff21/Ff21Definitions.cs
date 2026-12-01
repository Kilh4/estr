using System.Globalization;
using System.Text.RegularExpressions;

namespace Estr.ArchitectureTests.Ff21;

/// <summary>Parenthesis and comma helpers over lexed text (no literal or comment is left in it).</summary>
internal static class Sql
{
    /// <summary>The comma-separated elements of the parenthesised group that opens at or after <paramref name="from"/>.</summary>
    public static List<string> Group(string text, int from)
    {
        var open = text.IndexOf('(', from);
        if (open < 0)
        {
            return [];
        }

        var close = MatchingParen(text, open);
        return SplitTopLevel(text[(open + 1)..Math.Min(close, text.Length)]);
    }

    public static int MatchingParen(string text, int open)
    {
        var depth = 0;
        for (var i = text.IndexOf('(', open); i >= 0 && i < text.Length; i++)
        {
            depth += text[i] == '(' ? 1 : text[i] == ')' ? -1 : 0;
            if (depth == 0)
            {
                return i;
            }
        }

        return text.Length;
    }

    public static List<string> SplitTopLevel(string text)
    {
        var parts = new List<string>();
        var depth = 0;
        var start = 0;
        for (var i = 0; i < text.Length; i++)
        {
            depth += text[i] == '(' ? 1 : text[i] == ')' ? -1 : 0;
            if (text[i] == ',' && depth == 0)
            {
                parts.Add(text[start..i]);
                start = i + 1;
            }
        }

        parts.Add(text[start..]);
        return parts;
    }

    public static string Unqualified(string name) => name.Split('.')[^1].Trim().ToLowerInvariant();
}

/// <summary>What FF-21 reads of a currency_scale definition: the (code, scale) pairs, and every problem that stops it being read.</summary>
internal sealed record CurrencyScaleRead(IReadOnlyDictionary<string, int> Scales, IReadOnlyList<string> Problems);

/// <summary>FF-21 on the money definitions themselves (ADR-039 W7): money_amount, currency_scale and amount_at_currency_scale.</summary>
internal static partial class Ff21Definitions
{
    /// <summary>Whether the script alters, replaces, renames or drops money_amount, currency_scale or amount_at_currency_scale.</summary>
    public static bool TouchesMoneyDefinitions(string sql)
    {
        var lexed = Ff21Lexer.Lex(sql, keepLiterals: false);
        return MoneyDefinitionChange().IsMatch(lexed.Plain.ToLowerInvariant())
            || lexed.Bodies.Any(b => MoneyDefinitionChange().IsMatch(Ff21Lexer.Lex(b, keepLiterals: true).Plain.ToLowerInvariant()) || TouchesMoneyDefinitions(b));
    }

    public static bool DefinesCurrencyScale(string sql) =>
        CurrencyScaleDefinition().IsMatch(Ff21Lexer.Lex(sql, keepLiterals: false).Plain);

    /// <summary>Tables that hold a money_amount column, in the order the script names them.</summary>
    public static IReadOnlyList<string> MoneyTables(string sql)
    {
        var seen = new List<string>();
        foreach (var statement in Ff21Lexer.Lex(sql, keepLiterals: false).Plain.ToLowerInvariant().Split(';'))
        {
            var target = TableTarget().Match(statement.Trim());
            if (target.Success && MoneyAmountWord().IsMatch(statement) && !seen.Contains(target.Groups["name"].Value))
            {
                seen.Add(target.Groups["name"].Value);
            }
        }

        return seen;
    }

    /// <summary>What a preflight for a change of money_amount or currency_scale does not read: money tables, and the currency column.</summary>
    public static IReadOnlyList<string> PreflightCoverage(string preflightSql, IEnumerable<string> moneyTables)
    {
        var text = Ff21Lexer.Lex(preflightSql, keepLiterals: true).Plain.ToLowerInvariant();
        var missing = moneyTables.Where(t => !Regex.IsMatch(text, $@"\b{Regex.Escape(t)}\b", RegexOptions.CultureInvariant)).ToList();
        if (!Regex.IsMatch(text, @"\bcurrency\b", RegexOptions.CultureInvariant))
        {
            missing.Add("the currency column");
        }

        return missing;
    }

    /// <summary>
    /// The last currency_scale the script defines, read as CASE code WHEN 'XXX' THEN n … END. A code that is not three upper-case
    /// letters, a code given twice, an ELSE, or no WHEN at all is a named problem, never a crash and never a guess.
    /// </summary>
    public static CurrencyScaleRead CurrencyScales(string sql)
    {
        var text = Ff21Lexer.Lex(sql, keepLiterals: true).Plain;
        var definition = CurrencyScaleDefinition().Matches(text).LastOrDefault();
        if (definition is null)
        {
            return new CurrencyScaleRead(new Dictionary<string, int>(), ["no currency_scale definition"]);
        }

        var end = text.IndexOf(';', definition.Index);
        var body = end < 0 ? text[definition.Index..] : text[definition.Index..end];
        var scales = new Dictionary<string, int>(StringComparer.Ordinal);
        var problems = new List<string>();
        foreach (Match m in CaseWhen().Matches(body))
        {
            var code = m.Groups["code"].Value;
            if (!IsoCode().IsMatch(code))
            {
                problems.Add($"currency literal '{code}' must be three upper-case letters (ISO 4217), as the currency columns hold it");
            }
            else if (!scales.TryAdd(code, int.Parse(m.Groups["scale"].Value, CultureInfo.InvariantCulture)))
            {
                problems.Add($"{code} is given twice: one WHEN per currency");
            }
        }

        if (ElseBranch().IsMatch(body))
        {
            problems.Add("ELSE gives every other currency a scale: name each currency in its own WHEN, so an unknown one stays NULL and is refused");
        }

        if (scales.Count == 0 && problems.Count == 0)
        {
            problems.Add("currency_scale must be written as CASE code WHEN 'XXX' THEN n … END so FF-21 can read it");
        }

        return new CurrencyScaleRead(scales, problems);
    }

    /// <summary>ADR-039 W7: a new currency_scale never removes a currency and never lowers its scale (existing rows would become invalid).</summary>
    public static IReadOnlyList<string> ScaleRegressions(IReadOnlyDictionary<string, int> before, IReadOnlyDictionary<string, int> after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        var problems = new List<string>();
        foreach (var (code, scale) in before.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            if (!after.TryGetValue(code, out var next))
            {
                problems.Add($"{code} is removed (it had scale {scale})");
            }
            else if (next < scale)
            {
                problems.Add($"{code} scale lowered from {scale} to {next}");
            }
        }

        return problems;
    }

    // money_amount: CREATE/ALTER/DROP DOMAIN or TYPE (in any list, any schema); the two functions: CREATE [OR REPLACE], ALTER, DROP (in any
    // list); and anything renamed to one of the three names.
    [GeneratedRegex(@"\bcreate\s+domain\s+(?:if\s+not\s+exists\s+)?(?:\w+\.)?money_amount\b|\balter\s+(?:domain|type)\s+(?:\w+\.)?money_amount\b|\bdrop\s+(?:domain|type)\s+[^;]*?\bmoney_amount\b|\bcreate\s+(?:or\s+replace\s+)?function\s+(?:\w+\.)?(?:currency_scale|amount_at_currency_scale)\s*\(|\balter\s+function\s+(?:\w+\.)?(?:currency_scale|amount_at_currency_scale)\b|\bdrop\s+function\s+[^;]*?\b(?:currency_scale|amount_at_currency_scale)\b|\brename\s+to\s+(?:money_amount|currency_scale|amount_at_currency_scale)\b", RegexOptions.CultureInvariant)]
    private static partial Regex MoneyDefinitionChange();

    [GeneratedRegex(@"\bcreate\s+(?:or\s+replace\s+)?function\s+(?:\w+\.)?currency_scale\s*\(", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CurrencyScaleDefinition();

    [GeneratedRegex(@"\bwhen\s+'(?<code>[^']*)'(?:\s*::\s*\w+(?:\s*\(\s*\d+\s*\))?)?\s+then\s+(?<scale>\d+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CaseWhen();

    [GeneratedRegex(@"^[A-Z]{3}$", RegexOptions.CultureInvariant)]
    private static partial Regex IsoCode();

    [GeneratedRegex(@"\belse\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ElseBranch();

    [GeneratedRegex(@"^(?:create\s+(?:(?:global|local)\s+)?(?:(?:temp|temporary|unlogged)\s+)?table\s+(?:if\s+not\s+exists\s+)?|alter\s+table\s+(?:if\s+exists\s+)?(?:only\s+)?)(?:\w+\.)?(?<name>\w+)", RegexOptions.CultureInvariant)]
    private static partial Regex TableTarget();

    [GeneratedRegex(@"\bmoney_amount\b", RegexOptions.CultureInvariant)]
    private static partial Regex MoneyAmountWord();
}
