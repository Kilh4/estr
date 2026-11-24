using System.Text.RegularExpressions;

namespace Estr.ArchitectureTests;

/// <summary>FF-02 at source level: floating-point types used inside method bodies (locals, casts), not only in signatures.</summary>
public static partial class FloatingPointScan
{
    /// <summary>Tokens double/float/Half/System.Double/System.Single in C# code, ignoring comments and string or char literals.</summary>
    public static List<string> Tokens(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        var stripped = CommentsAndLiterals().Replace(code, m => new string(' ', m.Length));
        var lines = stripped.Split('\n');
        var hits = new List<string>();
        for (var i = 0; i < lines.Length; i++)
        {
            foreach (Match m in FloatingType().Matches(lines[i]))
            {
                hits.Add($"{i + 1}:{m.Value}");
            }
        }

        return hits;
    }

    [GeneratedRegex(@"//[^\n]*|/\*.*?\*/|@""(?:[^""]|"""")*""|""(?:\\.|[^""\\])*""|'(?:\\.|[^'\\])'", RegexOptions.Singleline)]
    private static partial Regex CommentsAndLiterals();

    [GeneratedRegex(@"\b(double|float|Half|System\.Double|System\.Single)\b")]
    private static partial Regex FloatingType();
}
