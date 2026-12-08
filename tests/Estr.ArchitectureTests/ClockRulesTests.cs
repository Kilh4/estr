using Microsoft.CodeAnalysis.CSharp;

namespace Estr.ArchitectureTests;

public sealed class ClockRulesTests
{
    [Fact]
    public void FF28_production_reads_time_through_TimeProvider()
    {
        var ct = TestContext.Current.CancellationToken;
        var src = Path.Combine(EstrAssemblies.RepoRoot, "src");
        var projects = Directory.EnumerateFiles(src, "*.csproj", SearchOption.AllDirectories)
            .Select(Path.GetDirectoryName)
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);

        var files = Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
            .Where(file => !Path.GetRelativePath(src, file).Split(Path.DirectorySeparatorChar).Any(d => d is "bin" or "obj"))
            .ToArray();
        Assert.NotEmpty(files);

        // The generated client has separate compatibility branches for .NET Core and older targets.
        var parseOptions = new[] { CSharpParseOptions.Default, CSharpParseOptions.Default.WithPreprocessorSymbols("NETCOREAPP3_1_OR_GREATER") };
        var violations = files.GroupBy(file => ProjectDirectory(file, projects))
            .SelectMany(project => parseOptions.SelectMany(options => ClockRules.Violations(project.Select(file => CSharpSyntaxTree.ParseText(
                File.ReadAllText(file), options, Path.GetRelativePath(EstrAssemblies.RepoRoot, file).Replace('\\', '/'), cancellationToken: ct)))))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        Assert.True(violations.Length == 0, string.Join(Environment.NewLine, violations));
    }

    [Theory]
    [InlineData("", "DateTime.Now", "DateTime.Now")]
    [InlineData("", "DateTime.UtcNow", "DateTime.UtcNow")]
    [InlineData("", "DateTime.Today", "DateTime.Today")]
    [InlineData("", "DateTimeOffset.Now", "DateTimeOffset.Now")]
    [InlineData("", "DateTimeOffset.UtcNow", "DateTimeOffset.UtcNow")]
    [InlineData("", "global::System.DateTime.UtcNow", "DateTime.UtcNow")]
    [InlineData("", "System.DateTimeOffset /* clock */ .UtcNow", "DateTimeOffset.UtcNow")]
    [InlineData("using static System.DateTime;", "Today", "DateTime.Today")]
    [InlineData("global using static System.DateTimeOffset;", "UtcNow", "DateTimeOffset.UtcNow")]
    [InlineData("using Alias = System.DateTimeOffset;", "Alias.Now", "DateTimeOffset.Now")]
    [InlineData("", "DateTime.@Now", "DateTime.Now")]
    public void FF28_flags_planted_wall_clock_access(string imports, string expression, string expected)
    {
        var tree = CSharpSyntaxTree.ParseText(imports + "\nclass Probe { object Clock() => " + expression + "; }", path: "Probe.cs",
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal($"Probe.cs:2: {expected}; use TimeProvider.", Assert.Single(ClockRules.Violations([tree])));
    }

    [Fact]
    public void FF28_resolves_global_static_imports_across_files()
    {
        var ct = TestContext.Current.CancellationToken;
        var imports = CSharpSyntaxTree.ParseText("global using static System.DateTime;", cancellationToken: ct);
        var source = CSharpSyntaxTree.ParseText("class Probe { object Clock() => UtcNow; }", path: "Probe.cs", cancellationToken: ct);
        Assert.Equal("Probe.cs:1: DateTime.UtcNow; use TimeProvider.", Assert.Single(ClockRules.Violations([imports, source])));
    }

    [Fact]
    public void FF28_ignores_comments_strings_and_unrelated_symbols()
    {
        var tree = CSharpSyntaxTree.ParseText("""
            using static System.DateTime;
            namespace Sample;
            class Probe
            {
                // System.DateTime.UtcNow and DateTime.Today
                string Text => "DateTimeOffset.Now";
                object Clock(TimeProvider time) => time.GetUtcNow();
                int Unrelated() => DateTime.UtcNow + Now;
                int Now => 0;
            }
            class DateTime { internal static int UtcNow => 0; }
            """, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Empty(ClockRules.Violations([tree]));
    }

    private static string? ProjectDirectory(string file, HashSet<string> projects)
    {
        for (var directory = Path.GetDirectoryName(file); directory is not null; directory = Path.GetDirectoryName(directory))
        {
            if (projects.Contains(directory))
            {
                return directory;
            }
        }

        return null;
    }
}
