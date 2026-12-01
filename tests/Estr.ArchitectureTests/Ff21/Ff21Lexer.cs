using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Estr.ArchitectureTests.Ff21;

/// <summary>A script read once: its text without comments and literals, and the dollar-quoted bodies taken out of it.</summary>
internal sealed record Lexed(string Plain, IReadOnlyList<string> Bodies);

/// <summary>
/// FF-21's lexer: one left-to-right pass over a migration, so nothing inside a literal or a comment can hide what follows it.
/// <list type="bullet">
/// <item>Comments (<c>--</c> and nested <c>/* */</c>) become a space.</item>
/// <item>A string literal (<c>'…'</c> with <c>''</c>, <c>E'…'</c> with backslash escapes) becomes <c>''</c>, unless literals are kept.</item>
/// <item>A quoted identifier becomes a safe word: camelCase boundaries become <c>_</c>, then it is lower-cased and every character
/// that is not a letter, a digit or <c>_</c> becomes <c>_</c> (<c>"Net-Amount"</c> → <c>net_amount</c>). Letters outside ASCII are
/// kept, so the rule on non-ASCII identifiers sees them.</item>
/// <item>A <c>$</c> inside an unquoted identifier becomes <c>_</c> (<c>amount$sar</c> → <c>amount_sar</c>).</item>
/// <item>A dollar-quoted body becomes a placeholder word and is returned in <see cref="Lexed.Bodies"/> (kept in place with literals).</item>
/// </list>
/// </summary>
internal static partial class Ff21Lexer
{
    public static Lexed Lex(string sql, bool keepLiterals)
    {
        ArgumentNullException.ThrowIfNull(sql);
        var plain = new StringBuilder(sql.Length);
        var bodies = new List<string>();
        var i = 0;
        while (i < sql.Length)
        {
            i = sql[i] switch
            {
                '-' when At(sql, i, "--") => SkipLineComment(sql, i, plain),
                '/' when At(sql, i, "/*") => SkipBlockComment(sql, i, plain),
                '\'' => ReadString(sql, i, plain, keepLiterals),
                '"' => ReadQuotedIdentifier(sql, i, plain),
                '$' when DollarTag(sql, i) is { } tag => ReadDollarBody(sql, i, tag, plain, bodies, keepLiterals),
                '$' when i > 0 && IsIdentifierChar(sql[i - 1]) => Append(plain, '_', i),
                _ => Append(plain, sql[i], i),
            };
        }

        return new Lexed(plain.ToString(), bodies);
    }

    /// <summary>The safe word of a quoted identifier's content (see the class summary).</summary>
    public static string SafeWord(string quoted)
    {
        var split = CamelBoundary().Replace(quoted, "_");
        var word = new StringBuilder(split.Length);
        foreach (var c in split.ToLowerInvariant())
        {
            word.Append(char.IsLetterOrDigit(c) || c == '_' ? c : '_');
        }

        return word.Length == 0 ? "_" : word.ToString();
    }

    private static bool At(string s, int i, string token) => string.CompareOrdinal(s, i, token, 0, token.Length) == 0;

    private static int Append(StringBuilder plain, char c, int i)
    {
        plain.Append(c);
        return i + 1;
    }

    private static int SkipLineComment(string sql, int i, StringBuilder plain)
    {
        var end = sql.IndexOf('\n', i);
        plain.Append(' ');
        return end < 0 ? sql.Length : end;
    }

    private static int SkipBlockComment(string sql, int i, StringBuilder plain)
    {
        var depth = 0;
        while (i < sql.Length)
        {
            if (At(sql, i, "/*"))
            {
                depth++;
                i += 2;
            }
            else if (At(sql, i, "*/"))
            {
                depth--;
                i += 2;
                if (depth == 0)
                {
                    break;
                }
            }
            else
            {
                i++;
            }
        }

        plain.Append(' ');
        return i;
    }

    private static int ReadString(string sql, int i, StringBuilder plain, bool keepLiterals)
    {
        var escapes = i > 0 && sql[i - 1] is 'E' or 'e' && (i < 2 || !IsIdentifierChar(sql[i - 2]));
        var start = i++;
        while (i < sql.Length)
        {
            if ((escapes && sql[i] == '\\') || (sql[i] == '\'' && i + 1 < sql.Length && sql[i + 1] == '\''))
            {
                i += 2;
            }
            else if (sql[i++] == '\'')
            {
                break;
            }
        }

        plain.Append(keepLiterals ? sql[start..Math.Min(i, sql.Length)] : "''");
        return i;
    }

    private static int ReadQuotedIdentifier(string sql, int i, StringBuilder plain)
    {
        var name = new StringBuilder();
        i++;
        while (i < sql.Length)
        {
            if (sql[i] == '"' && i + 1 < sql.Length && sql[i + 1] == '"')
            {
                name.Append('"');
                i += 2;
            }
            else if (sql[i] == '"')
            {
                i++;
                break;
            }
            else
            {
                name.Append(sql[i++]);
            }
        }

        plain.Append(SafeWord(name.ToString()));
        return i;
    }

    /// <summary>"$tag$" or "$$" at <paramref name="i"/>, not inside an identifier and not a positional parameter ($1).</summary>
    private static string? DollarTag(string sql, int i)
    {
        if (i > 0 && IsIdentifierChar(sql[i - 1]))
        {
            return null;
        }

        var match = DollarOpen().Match(sql, i);
        return match.Success && match.Index == i ? match.Value : null;
    }

    private static int ReadDollarBody(string sql, int i, string tag, StringBuilder plain, List<string> bodies, bool keepLiterals)
    {
        var start = i + tag.Length;
        var end = sql.IndexOf(tag, start, StringComparison.Ordinal);
        var body = end < 0 ? sql[start..] : sql[start..end];
        if (keepLiterals)
        {
            plain.Append(tag).Append(body).Append(tag);
        }
        else
        {
            plain.Append(" __body_").Append(bodies.Count.ToString(CultureInfo.InvariantCulture)).Append("__ ");
        }

        bodies.Add(body);
        return end < 0 ? sql.Length : end + tag.Length;
    }

    private static bool IsIdentifierChar(char c) => char.IsLetterOrDigit(c) || c is '_' or '$';

    [GeneratedRegex(@"\$(?:[A-Za-z_][A-Za-z0-9_]*)?\$", RegexOptions.CultureInvariant)]
    private static partial Regex DollarOpen();

    [GeneratedRegex(@"(?<=\p{Ll}|\p{Nd})(?=\p{Lu})|(?<=\p{Lu})(?=\p{Lu}\p{Ll})", RegexOptions.CultureInvariant)]
    private static partial Regex CamelBoundary();
}
