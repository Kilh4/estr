using System.Text.RegularExpressions;

namespace Estr.ArchitectureTests;

/// <summary>FF-17: the Windows program is native WPF. No WebView2, no CEF, no Electron, no embedded browser (owner decision).</summary>
public sealed partial class DesktopNativeOnlyTests
{
    [Fact]
    public void FF17_desktop_has_no_embedded_browser()
    {
        var dir = Path.Combine(EstrAssemblies.RepoRoot, "src", "Clients", "Estr.Desktop");
        var project = File.ReadAllText(Path.Combine(dir, "Estr.Desktop.csproj"));
        Assert.Contains("<UseWPF>true</UseWPF>", project, StringComparison.Ordinal);

        var offenders = new List<string>();
        foreach (var file in Directory.EnumerateFiles(dir, "*.*", SearchOption.AllDirectories)
                     .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                     .Where(f => f.EndsWith(".csproj", StringComparison.Ordinal) || f.EndsWith(".cs", StringComparison.Ordinal)
                                 || f.EndsWith(".xaml", StringComparison.Ordinal) || f.EndsWith("project.assets.json", StringComparison.Ordinal)))
        {
            foreach (Match m in Browser().Matches(WithoutComments(file, File.ReadAllText(file))))
            {
                offenders.Add($"{Path.GetRelativePath(dir, file)}: {m.Value}");
            }
        }

        Assert.Empty(offenders);
    }

    /// <summary>A comment that says "no WebView2" is not a use of WebView2; references, usings and elements are.</summary>
    private static string WithoutComments(string file, string text) =>
        file.EndsWith(".cs", StringComparison.Ordinal)
            ? CsComment().Replace(text, string.Empty)
            : file.EndsWith(".json", StringComparison.Ordinal) ? text : XmlComment().Replace(text, string.Empty);

    [GeneratedRegex(@"<!--.*?-->", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex XmlComment();

    [GeneratedRegex(@"//[^\n]*|/\*.*?\*/", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex CsComment();

    [GeneratedRegex(@"WebView2|CefSharp|Chromium|Electron|Photino|WebBrowser\b|Microsoft\.Web\.WebView", RegexOptions.CultureInvariant)]
    private static partial Regex Browser();
}
