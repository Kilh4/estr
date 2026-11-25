using System.Text.RegularExpressions;

namespace Estr.ArchitectureTests;

/// <summary>FF-17: the Windows program is native WPF. No WebView2, no CEF, no Electron, no embedded browser (owner decision). Every project under src is scanned, not only the desktop one.</summary>
public sealed partial class DesktopNativeOnlyTests
{
    [Fact]
    public void FF17_no_project_under_src_uses_an_embedded_browser()
    {
        var src = Path.Combine(EstrAssemblies.RepoRoot, "src");
        var files = ScannedFiles(src).Append(Path.Combine(EstrAssemblies.RepoRoot, "Directory.Packages.props")).ToList();
        Assert.True(files.Count(f => f.EndsWith(".csproj", StringComparison.Ordinal)) >= 10, "expected to scan every src project");
        Assert.Contains(files, f => f.EndsWith("Estr.Desktop.csproj", StringComparison.Ordinal));
        Assert.Contains(files, f => f.EndsWith("Directory.Packages.props", StringComparison.Ordinal));
        Assert.Contains(files, f => f.EndsWith("project.assets.json", StringComparison.Ordinal));

        var offenders = files.SelectMany(f => Offenders(f, File.ReadAllText(f)).Select(o => $"{Path.GetRelativePath(EstrAssemblies.RepoRoot, f)}: {o}")).ToList();
        Assert.Empty(offenders);
    }

    [Fact]
    public void FF17_desktop_is_a_wpf_project()
    {
        var project = File.ReadAllText(Path.Combine(EstrAssemblies.RepoRoot, "src", "Clients", "Estr.Desktop", "Estr.Desktop.csproj"));
        Assert.Contains("<UseWPF>true</UseWPF>", project, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("a/X.csproj", "<ItemGroup><PackageReference Include=\"Microsoft.Web.WebView2\" Version=\"1\" /></ItemGroup>", "Microsoft.Web.WebView")]
    [InlineData("a/Directory.Packages.props", "<PackageVersion Include=\"CefSharp.Wpf\" Version=\"1\" />", "CefSharp")]
    [InlineData("a/MainWindow.xaml", "<Window><WebBrowser x:Name=\"b\" /></Window>", "WebBrowser")]
    [InlineData("a/View.cs", "using Microsoft.Web.WebView2.Wpf;", "Microsoft.Web.WebView")]
    [InlineData("a/View.cs", "var c = new Photino.NET.PhotinoWindow();", "Photino")]
    [InlineData("a/obj/project.assets.json", "\"Microsoft.Web.WebView2/1.0.0\": { }", "Microsoft.Web.WebView")]
    [InlineData("a/X.csproj", "<!-- no WebView2 -->\n<PackageReference Include=\"Electron.NET\" />", "Electron")]
    [InlineData("a/View.cs", "// WebView2 is forbidden\nvar x = Chromium.Start();", "Chromium")]
    public void FF17_scanner_catches_a_browser_in_any_kind_of_file(string file, string text, string expected) =>
        Assert.Equal(expected, Offenders(file, text).Distinct(StringComparer.Ordinal).Single());

    [Theory]
    [InlineData("a/X.csproj", "<!-- WebView2, CefSharp and Electron are banned here -->")]
    [InlineData("a/Directory.Packages.props", "<PackageVersion Include=\"Microsoft.Extensions.Logging\" Version=\"10.0.0\" />")]
    [InlineData("a/View.cs", "// no WebView2\n/* CefSharp */\nvar ok = 1;")]
    [InlineData("a/MainWindow.xaml", "<Window><!-- WebBrowser --><Grid /></Window>")]
    public void FF17_scanner_ignores_comments_and_clean_files(string file, string text) =>
        Assert.Empty(Offenders(file, text));

    private static IEnumerable<string> ScannedFiles(string src) =>
        Directory.EnumerateFiles(src, "*.*", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(f => f.EndsWith(".csproj", StringComparison.Ordinal) || f.EndsWith(".cs", StringComparison.Ordinal)
                        || f.EndsWith(".xaml", StringComparison.Ordinal) || f.EndsWith("project.assets.json", StringComparison.Ordinal));

    /// <summary>The browser names found in one file, after removing comments (a comment that says "no WebView2" is not a use of WebView2).</summary>
    private static List<string> Offenders(string file, string text) =>
        Browser().Matches(WithoutComments(file, text)).Select(m => m.Value).ToList();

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
