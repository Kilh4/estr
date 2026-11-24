using System.Text.RegularExpressions;

namespace Estr.ArchitectureTests;

/// <summary>
/// FF-18: the visual identity has one source. Colours live in design/tokens.json and reach the screens only through the
/// generated files (web/src/tokens.css, src/Clients/Estr.Desktop/Themes/Tokens.xaml). A hex colour anywhere else in a
/// renderer is a drift from the identity (docs/design/identity.md).
/// </summary>
public sealed partial class IdentityTokensTests
{
    private static readonly string[] Extensions = [".xaml", ".css", ".scss", ".ts", ".html"];

    private static readonly string[] Generated =
    [
        Path.Combine("web", "src", "tokens.css"),
        Path.Combine("src", "Clients", "Estr.Desktop", "Themes", "Tokens.xaml"),
    ];

    [Fact]
    public void FF18_no_colour_outside_the_design_tokens()
    {
        var root = EstrAssemblies.RepoRoot;
        var offenders = new List<string>();
        foreach (var dir in new[] { Path.Combine(root, "src", "Clients"), Path.Combine(root, "web", "src") }.Where(Directory.Exists))
        {
            foreach (var file in Directory.EnumerateFiles(dir, "*.*", SearchOption.AllDirectories)
                         .Where(f => Extensions.Contains(Path.GetExtension(f), StringComparer.Ordinal))
                         .Where(f => !IsBuildOutput(f))
                         .Where(f => !Generated.Contains(Path.GetRelativePath(root, f), StringComparer.Ordinal)))
            {
                var lines = File.ReadAllLines(file);
                for (var i = 0; i < lines.Length; i++)
                {
                    // The browser's address-bar colour is a meta tag, not a style; it carries the cobalt itself.
                    if (lines[i].Contains("theme-color", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    foreach (Match m in HexColour().Matches(lines[i]))
                    {
                        offenders.Add($"{Path.GetRelativePath(root, file)}:{i + 1}: {m.Value}");
                    }
                }
            }
        }

        Assert.Empty(offenders);
    }

    [Fact]
    public void FF18_generated_token_files_exist()
    {
        foreach (var file in Generated)
        {
            Assert.True(File.Exists(Path.Combine(EstrAssemblies.RepoRoot, file)), $"{file} is missing: run node tools/design-tokens/build.mjs");
        }
    }

    private static bool IsBuildOutput(string path)
    {
        var sep = Path.DirectorySeparatorChar;
        return path.Contains($"{sep}bin{sep}", StringComparison.Ordinal) || path.Contains($"{sep}obj{sep}", StringComparison.Ordinal)
            || path.Contains($"{sep}node_modules{sep}", StringComparison.Ordinal);
    }

    [GeneratedRegex(@"(?<![&\w])#(?:[0-9A-Fa-f]{8}|[0-9A-Fa-f]{6}|[0-9A-Fa-f]{3})\b", RegexOptions.CultureInvariant)]
    private static partial Regex HexColour();
}
