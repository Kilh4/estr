using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Estr.ArchitectureTests;

/// <summary>
/// FF-24: hazards a text scan can prove (owner's order 2026-12-03, defect catalog D/R/T items mapped in
/// docs/engineering/defect-checklist-estr.md). SQL is read from every database/**/*.sql file and from every SQL string literal in
/// the C# sources (Roslyn tokens, so C# code such as LINQ's Count(...) is never mistaken for SQL).
///   not-in-subquery  NOT IN (SELECT ...) returns no row at all as soon as the subquery yields one NULL: use NOT EXISTS.
///   between-time     BETWEEN on a time column includes both ends, so a moment belongs to two ranges: use a half-open range.
///   count-column     COUNT(col) silently skips NULLs; say so with an allow marker when that is the point (LEFT JOIN counts).
///   union            UNION removes duplicates and sorts; write UNION ALL unless removing duplicates is the point.
///   order-unique     LIMIT needs an ORDER BY that ends on a unique key (id, seq, or a marked unique column), or pages repeat or skip rows.
///   digit-class      In .NET, \d matches Arabic-Indic and other digits too; write [0-9] or use RegexOptions.ECMAScript.
/// A deliberate exception carries `estr-allow:&lt;rule&gt; &lt;reason of at least 10 characters&gt;` inside the same statement or literal.
/// </summary>
public static partial class SqlAndTextHazards
{
    public sealed record Finding(string Where, string Rule, string Text)
    {
        public override string ToString() => $"{Where}: {Rule}: {Text}";
    }

    private static readonly string[] TimeHints = ["_at", "_on", "date", "time", "valid_from", "valid_to", "occurred", "due", "period"];

    /// <summary>Hazards in one SQL text (a .sql file or one C# literal).</summary>
    public static IEnumerable<Finding> CheckSql(string where, string sql)
    {
        foreach (var statement in Statements(sql))
        {
            var bare = StripComments(statement);
            bool Allowed(string rule) => AllowMarker().Matches(statement).Any(m => m.Groups[1].Value == rule && m.Groups[2].Value.Trim().Length >= 10);

            if (NotInSubquery().IsMatch(bare) && !Allowed("not-in-subquery"))
            {
                yield return new(where, "not-in-subquery", Snip(NotInSubquery().Match(bare).Value));
            }

            foreach (Match m in Between().Matches(bare))
            {
                var column = m.Groups[1].Value.ToLowerInvariant();
                if (TimeHints.Any(column.Contains) && !Allowed("between-time"))
                {
                    yield return new(where, "between-time", Snip(m.Value));
                }
            }

            foreach (Match m in CountColumn().Matches(bare))
            {
                if (!Allowed("count-column"))
                {
                    yield return new(where, "count-column", Snip(m.Value));
                }
            }

            if (UnionWithoutAll().IsMatch(bare) && !Allowed("union"))
            {
                yield return new(where, "union", Snip(UnionWithoutAll().Match(bare).Value));
            }

            foreach (var query in LimitedQueries(bare))
            {
                var order = LastOrderBy().Match(query);
                var unique = order.Success && UniqueKey().IsMatch(order.Groups[1].Value);
                if (!unique && !Allowed("order-unique"))
                {
                    yield return new(where, "order-unique", Snip(order.Success ? order.Value + " ... LIMIT" : "LIMIT without ORDER BY"));
                }
            }
        }
    }

    /// <summary>Hazards in one C# file: SQL in its string literals, and \d in any literal.</summary>
    public static IEnumerable<Finding> CheckCSharp(string where, string code)
    {
        var root = CSharpSyntaxTree.ParseText(code).GetRoot();
        foreach (var literal in Literals(root))
        {
            var line = literal.Node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
            var at = $"{where}:{line}";
            if (LooksLikeSql().IsMatch(literal.Text))
            {
                foreach (var f in CheckSql(at, literal.Text))
                {
                    yield return f;
                }
            }

            if (literal.Text.Contains(@"\d", StringComparison.Ordinal) && !AllowMarker().Matches(literal.Context).Any(m => m.Groups[1].Value == "digit-class")
                && !literal.Context.Contains("RegexOptions.ECMAScript", StringComparison.Ordinal))
            {
                yield return new(at, "digit-class", Snip(literal.Text));
            }
        }
    }

    /// <summary>Every string literal's value (interpolations become a placeholder) with the text of its statement, for allow markers and options.</summary>
    private static IEnumerable<(SyntaxNode Node, string Text, string Context)> Literals(SyntaxNode root)
    {
        foreach (var node in root.DescendantNodes())
        {
            string? text = node switch
            {
                LiteralExpressionSyntax l when l.IsKind(SyntaxKind.StringLiteralExpression) => l.Token.ValueText,
                InterpolatedStringExpressionSyntax i => string.Concat(i.Contents.Select(c => c is InterpolatedStringTextSyntax t ? t.TextToken.ValueText : " __x__ ")),
                _ => null,
            };
            if (text is null || node.Parent is InterpolatedStringExpressionSyntax)
            {
                continue;
            }

            var statement = node.AncestorsAndSelf().FirstOrDefault(a => a is StatementSyntax or MemberDeclarationSyntax) ?? node;
            yield return (node, text, statement.ToFullString());
        }
    }

    private static IEnumerable<string> Statements(string sql) => sql.Split(';').Where(s => !string.IsNullOrWhiteSpace(s));

    private static string StripComments(string sql) => SqlString().Replace(LineComment().Replace(BlockComment().Replace(sql, " "), " "), "''");

    /// <summary>Each SELECT that carries a LIMIT, innermost first: the text from the nearest preceding SELECT up to the LIMIT.</summary>
    private static IEnumerable<string> LimitedQueries(string sql)
    {
        foreach (Match limit in Limit().Matches(sql))
        {
            var before = sql[..limit.Index];
            var depth = 0;
            var start = 0;
            for (var i = before.Length - 1; i >= 0; i--)
            {
                if (before[i] == ')') { depth++; }
                else if (before[i] == '(') { if (depth == 0) { start = i + 1; break; } depth--; }
            }

            yield return before[start..];
        }
    }

    private static string Snip(string s)
    {
        var one = Whitespace().Replace(s, " ").Trim();
        return one.Length <= 120 ? one : one[..117] + "...";
    }

    [GeneratedRegex(@"estr-allow:([a-z-]+)([^\r\n*]*)")] private static partial Regex AllowMarker();
    [GeneratedRegex(@"\bNOT\s+IN\s*\(\s*SELECT\b", RegexOptions.IgnoreCase)] private static partial Regex NotInSubquery();
    [GeneratedRegex(@"([A-Za-z_][A-Za-z_0-9.]*)\s+BETWEEN\b", RegexOptions.IgnoreCase)] private static partial Regex Between();
    [GeneratedRegex(@"\bCOUNT\s*\(\s*(?!\*\s*\))(?!1\s*\))(?:DISTINCT\s+)?[A-Za-z_][A-Za-z_0-9.]*\s*\)", RegexOptions.IgnoreCase)] private static partial Regex CountColumn();
    [GeneratedRegex(@"\bUNION\b(?!\s+ALL\b)", RegexOptions.IgnoreCase)] private static partial Regex UnionWithoutAll();
    [GeneratedRegex(@"(?<![@\w])LIMIT\b", RegexOptions.IgnoreCase)] private static partial Regex Limit();
    [GeneratedRegex(@"\bORDER\s+BY\b((?:(?!\bORDER\s+BY\b).)*)$", RegexOptions.IgnoreCase | RegexOptions.Singleline)] private static partial Regex LastOrderBy();
    [GeneratedRegex(@"\b(id|seq)\b", RegexOptions.IgnoreCase)] private static partial Regex UniqueKey();
    [GeneratedRegex(@"\b(SELECT|INSERT|UPDATE|DELETE)\b[\s\S]*\b(FROM|INTO|SET|WHERE)\b", RegexOptions.IgnoreCase)] private static partial Regex LooksLikeSql();
    [GeneratedRegex(@"--[^\r\n]*")] private static partial Regex LineComment();
    [GeneratedRegex(@"/\*[\s\S]*?\*/")] private static partial Regex BlockComment();
    [GeneratedRegex(@"\s+")] private static partial Regex Whitespace();
    [GeneratedRegex(@"'(?:[^']|'')*'")] private static partial Regex SqlString();
}
