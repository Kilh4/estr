using System.Collections.Immutable;
using System.Text.RegularExpressions;
using Estr.Analyzers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Estr.ArchitectureTests;

/// <summary>
/// FF-02 / FF-19 policy: ESTR0001 and ESTR0002 have no exemption and no bypass. Nothing in the repository may suppress them, hide a file from them
/// (generated-code markers), switch analyzers off, or reach them through a property, a workflow flag or a category/severity setting, and the build wiring
/// that makes them errors must stay in place. The only lifted line in the repository is the typeof(double) list of MoneyTypeTests, which has to name the
/// types it hunts. Every detector is a pure function with its own bypass samples; the scan then runs them over the real repository.
/// </summary>
public sealed partial class FloatingPointPolicyTests
{
    private const string Reflection = "tests/Estr.ArchitectureTests/MoneyTypeTests.cs";
    private const string AnalyzersProps = "eng/analyzers.props";

    private static readonly string[] WorkflowPatterns = [@"nowarn", @"RunAnalyzers", @"ESTR000[0-9]", @"WarningsNotAsErrors", @"TreatWarningsAsErrors\s*=\s*false", @"warnaserror-"];

    private static readonly string[] ProjectRoots = ["src", "tests"];

    // .work holds git-ignored task folders and delegated clones (estr-multi-model); their code is checked here once it is merged.
    private static readonly string[] ExcludedDirectories = [".git", "bin", "obj", "node_modules", "artifacts", ".claude-flow", ".vs", ".work"];

    // ---- the real repository ----

    [Fact]
    public void FF02_nothing_in_the_repository_suppresses_or_hides_a_file_from_the_estr_analyzers()
    {
        var root = EstrAssemblies.RepoRoot;
        var files = RepositoryFiles(root).ToList();
        Assert.Contains(files, f => f.Relative == AnalyzersProps);
        Assert.Contains(files, f => f.Relative == ".github/workflows/ci.yml");
        Assert.True(files.Count(f => f.Relative.EndsWith(".cs", StringComparison.Ordinal)) > 100, "expected to scan every .cs file");

        var offenders = files.SelectMany(f => Violations(f.Relative, File.ReadAllText(f.Path)).Select(v => $"{f.Relative}: {v}")).ToList();
        Assert.True(offenders.Count == 0, "bypasses of ESTR0001/ESTR0002:\n" + string.Join("\n", offenders));
    }

    [Fact]
    public void FF02_the_single_allowed_suppression_exists_and_is_one_line()
    {
        var text = File.ReadAllText(Path.Combine(EstrAssemblies.RepoRoot, Reflection));
        var disable = Regex.Matches(text, @"#pragma warning disable ESTR0002", RegexOptions.CultureInvariant);
        var restore = Regex.Matches(text, @"#pragma warning restore ESTR0002", RegexOptions.CultureInvariant);
        Assert.Single(disable);
        Assert.Single(restore);
        var between = text[(disable[0].Index + disable[0].Length)..restore[0].Index].Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
        Assert.Single(between);
    }

    [Fact]
    public void FF02_the_analyzers_are_wired_into_every_project_as_errors_and_are_released()
    {
        var root = EstrAssemblies.RepoRoot;
        var props = File.ReadAllText(Path.Combine(root, "eng", "analyzers.props"));
        Assert.Matches(@"<WarningsAsErrors>[^<]*ESTR0001[^<]*ESTR0002[^<]*</WarningsAsErrors>", props);
        Assert.Contains("Estr.Analyzers.csproj", props, StringComparison.Ordinal);
        var releases = File.ReadAllText(Path.Combine(root, "eng", "Estr.Analyzers", "AnalyzerReleases.Unshipped.md"))
            + File.ReadAllText(Path.Combine(root, "eng", "Estr.Analyzers", "AnalyzerReleases.Shipped.md"));
        Assert.Contains("ESTR0001 | Estr.Money | Error", releases, StringComparison.Ordinal);
        Assert.Contains("ESTR0002 | Estr.Money | Error", releases, StringComparison.Ordinal);
    }

    /// <summary>
    /// The real analyzers run over every .cs file of every src and tests project with every file declared generated (generated_code = true),
    /// so that neither a marker nor a config can hide anything. A planted violation proves the run is not vacuous.
    /// </summary>
    [Fact]
    public async Task FF02_the_real_analyzers_find_nothing_in_any_src_or_tests_file_even_with_generated_code_handling_forced_on()
    {
        var root = EstrAssemblies.RepoRoot;
        var references = Directory.EnumerateFiles(Path.GetDirectoryName(typeof(object).Assembly.Location)!, "*.dll")
            .Concat(((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? string.Empty).Split(Path.PathSeparator))
            .Where(p => p.EndsWith(".dll", StringComparison.Ordinal) && !p.Contains("Estr.Analyzers", StringComparison.Ordinal))
            .DistinctBy(Path.GetFileName)
            .Select(p => (MetadataReference)MetadataReference.CreateFromFile(p))
            .ToList();
        var found = new List<string>();
        var analysed = 0;
        foreach (var project in ProjectDirectories(root))
        {
            var trees = SourceFiles(project).Where(f => !f.EndsWith("MoneyTypeTests.cs", StringComparison.Ordinal))
                .Select(f => CSharpSyntaxTree.ParseText(File.ReadAllText(f), new CSharpParseOptions(LanguageVersion.Latest), f, cancellationToken: TestContext.Current.CancellationToken)).ToList();
            trees.Add(CSharpSyntaxTree.ParseText(GlobalUsings, new CSharpParseOptions(LanguageVersion.Latest), "GlobalUsings.cs", cancellationToken: TestContext.Current.CancellationToken));
            analysed += trees.Count;
            var diagnostics = await Analyze(trees, references);
            found.AddRange(diagnostics.Select(d => $"{Path.GetRelativePath(root, d.Location.SourceTree?.FilePath ?? project)}: {d.Id} {d.GetMessage(System.Globalization.CultureInfo.InvariantCulture)}"));
        }

        Assert.True(analysed > 150, $"expected to analyse every src and tests file, analysed {analysed}");
        Assert.Empty(found);

        var planted = await Analyze([CSharpSyntaxTree.ParseText("// <auto-generated/>\n[System.CodeDom.Compiler.GeneratedCode(\"t\", \"1\")] class P { double X = 1.5; Estr.Kernel.Money M = default!; }", new CSharpParseOptions(LanguageVersion.Latest), "Planted.cs", cancellationToken: TestContext.Current.CancellationToken)], references);
        Assert.Equal(["ESTR0001", "ESTR0002", "ESTR0002"], planted.Select(d => d.Id).Order(StringComparer.Ordinal));
    }

    // ---- the detectors, each with the bypass attempts it must catch ----

    [Theory]
    [InlineData("src/A/X.cs", "#pragma warning disable ESTR0002")]
    [InlineData("src/A/X.cs", "#pragma warning disable ESTR0001")]
    [InlineData("src/A/X.cs", "#pragma warning disable CS1591, ESTR0002")]
    [InlineData("src/A/X.cs", "#pragma warning disable")]
    [InlineData("src/A/X.cs", "#pragma warning disable // everything")]
    [InlineData("src/A/X.cs", "#pragma   warning   disable   ")]
    [InlineData("src/A/X.cs", "#pragma warning disable CS1591,\n    CA1305,\n    ESTR0002")]
    [InlineData("src/A/X.cs", "[assembly: System.Diagnostics.CodeAnalysis.SuppressMessage(\"Estr.Money\", \"ESTR0002\")]")]
    [InlineData("src/A/X.cs", "[SuppressMessage(\"Estr.Money\", \"ESTR0001:default\")]")]
    [InlineData("src/A/X.cs", "[SuppressMessage(\"Estr.Money\", \"CA1000\")]")]
    [InlineData("src/A/X.cs", "// <auto-generated/>\nclass X { double D; }")]
    [InlineData("src/A/X.cs", "// <auto-generated>\n// x\n// </auto-generated>")]
    [InlineData("src/A/X.cs", "// <autogenerated />")]
    [InlineData("src/A/X.cs", "[System.CodeDom.Compiler.GeneratedCode(\"t\", \"1\")] class X { }")]
    [InlineData("src/A/X.cs", "[GeneratedCodeAttribute(\"t\", \"1\")] class X { }")]
    [InlineData("src/A/X.cs", "[System.Runtime.CompilerServices.CompilerGenerated] class X { }")]
    [InlineData("src/A/X.cs", "[assembly: CompilerGenerated]")]
    public void FF02_source_bypass_is_detected(string file, string text) =>
        Assert.NotEmpty(Violations(file, text));

    [Theory]
    [InlineData("src/A/X.cs", "#pragma warning disable CS1591")]
    [InlineData("src/A/X.cs", "#pragma warning disable CS1591, CA1305 // docs")]
    [InlineData("src/A/X.cs", "#pragma warning restore ESTR0002")]
    [InlineData("src/A/X.cs", "// ESTR0002 is never suppressed")]
    [InlineData("src/A/X.cs", "[GeneratedRegex(\"a\")] static partial Regex R();")]
    [InlineData("src/A/X.cs", "[SuppressMessage(\"Design\", \"CA1000\")]")]
    [InlineData("src/A/X.cs", "using System.Runtime.CompilerServices; var t = typeof(CompilerGeneratedAttribute);")]
    [InlineData("src/A/X.cs", "class X { double Auto; /* generated by hand? no */ }")]
    public void FF02_source_ordinary_text_is_not_flagged(string file, string text) =>
        Assert.Empty(Violations(file, text));

    [Theory]
    [InlineData("src/A/A.csproj", "<Project><PropertyGroup><NoWarn>$(NoWarn);ESTR0002</NoWarn></PropertyGroup></Project>")]
    [InlineData("src/A/A.csproj", "<Project><PropertyGroup><Hide>ESTR0002</Hide><NoWarn>$(NoWarn);$(Hide)</NoWarn></PropertyGroup></Project>")]
    [InlineData("src/A/A.csproj", "<Project><PropertyGroup><NoWarn>$(NoWarn);$(Quiet)</NoWarn></PropertyGroup></Project>")]
    [InlineData("Directory.Build.props", "<Project><PropertyGroup><NoWarn>CS1591;ESTR0001;CA1848</NoWarn></PropertyGroup></Project>")]
    [InlineData("Directory.Build.targets", "<Project><PropertyGroup><WarningsNotAsErrors>ESTR0002</WarningsNotAsErrors></PropertyGroup></Project>")]
    [InlineData("eng/other.props", "<Project><PropertyGroup><WarningsAsErrors>$(WarningsAsErrors);ESTR0002</WarningsAsErrors></PropertyGroup></Project>")]
    [InlineData("eng/analyzers.props", "<Project><PropertyGroup><WarningsAsErrors>$(WarningsAsErrors);RS0030;ESTR0001;ESTR0002</WarningsAsErrors><NoWarn>ESTR0002</NoWarn></PropertyGroup></Project>")]
    [InlineData("src/A/A.csproj", "<Project><PropertyGroup><RunAnalyzers>false</RunAnalyzers></PropertyGroup></Project>")]
    [InlineData("src/A/A.csproj", "<Project><PropertyGroup><RunAnalyzersDuringBuild>False</RunAnalyzersDuringBuild></PropertyGroup></Project>")]
    [InlineData("eng/x.targets", "<Project><ItemGroup><Analyzer Remove=\"@(Analyzer)\" /></ItemGroup></Project>")]
    [InlineData("eng/x.targets", "<Project><ItemGroup><ProjectReference Remove=\"..\\..\\eng\\Estr.Analyzers\\Estr.Analyzers.csproj\" /></ItemGroup></Project>")]
    [InlineData("src/A/A.csproj", "<Project><ItemGroup><ProjectReference Include=\"..\\..\\eng\\Estr.Analyzers\\Estr.Analyzers.csproj\" Condition=\"'$(Configuration)' == 'Debug'\" /></ItemGroup></Project>")]
    [InlineData("eng/analyzers.props", "<Project><ItemGroup><ProjectReference Include=\"x\\Estr.Analyzers\\Estr.Analyzers.csproj\" Condition=\"'$(MSBuildProjectName)' != 'Estr.Web'\" /></ItemGroup></Project>")]
    [InlineData("src/.editorconfig", "[*.cs]\ndotnet_diagnostic.ESTR0002.severity = none")]
    [InlineData("src/x.globalconfig", "is_global = true\ndotnet_diagnostic.ESTR0001.severity = suggestion")]
    [InlineData("tests/.editorconfig", "[*.cs]\ngenerated_code = true")]
    [InlineData(".editorconfig", "[*.cs]\ndotnet_analyzer_diagnostic.severity = none")]
    [InlineData(".editorconfig", "[*.cs]\ndotnet_analyzer_diagnostic.category-Estr.Money.severity = none")]
    [InlineData("eng/estr.editorconfig", "[*.cs]\ndotnet_diagnostic.ESTR0002.severity = warning")]
    [InlineData(".github/workflows/ci.yml", "      - run: dotnet build Estr.sln -p:NoWarn=ESTR0002")]
    [InlineData(".github/workflows/ci.yml", "      - run: dotnet build Estr.sln /p:NoWarn=\"CS1591;ESTR0001\"")]
    [InlineData(".github/workflows/ci.yml", "      - run: dotnet build Estr.sln -nowarn:ESTR0002")]
    [InlineData(".github/workflows/ci.yml", "      - run: dotnet build Estr.sln /nowarn:ESTR0002")]
    [InlineData(".github/workflows/ci.yml", "      - run: dotnet build Estr.sln -p:RunAnalyzers=false")]
    [InlineData(".github/workflows/ci.yml", "      - run: dotnet build Estr.sln -p:RunAnalyzersDuringBuild=false")]
    [InlineData(".github/workflows/ci.yml", "      - run: dotnet build Estr.sln -p:WarningsNotAsErrors=ESTR0002")]
    [InlineData(".github/workflows/ci.yml", "      - run: dotnet build Estr.sln -p:TreatWarningsAsErrors=false")]
    [InlineData(".github/workflows/release.yaml", "        run: dotnet build -warnaserror-")]
    [InlineData(".github/workflows/ci.yml", "    env:\n      ESTR0002: off")]
    public void FF02_build_bypass_is_detected(string file, string text) =>
        Assert.NotEmpty(Violations(file, text));

    [Fact]
    public void FF02_the_exact_wiring_in_analyzers_props_is_allowed_and_nothing_else_in_it()
    {
        const string allowed = """
            <Project>
              <!-- ESTR0001 and ESTR0002 are mentioned in comments only. -->
              <ItemGroup Condition="'$(MSBuildProjectExtension)' == '.csproj'">
                <ProjectReference Include="$(MSBuildThisFileDirectory)Estr.Analyzers\Estr.Analyzers.csproj"
                                  OutputItemType="Analyzer" ReferenceOutputAssembly="false" SkipGetTargetFrameworkProperties="true"
                                  Condition="'$(MSBuildProjectName)' != 'Estr.Analyzers'" />
              </ItemGroup>
              <PropertyGroup>
                <WarningsAsErrors>$(WarningsAsErrors);RS0030;ESTR0001;ESTR0002</WarningsAsErrors>
                <NoWarn>$(NoWarn);CA1848;CA1873;CA1515;CA1716</NoWarn>
              </PropertyGroup>
            </Project>
            """;
        Assert.Empty(Violations(AnalyzersProps, allowed));
        Assert.Empty(Violations("tests/Estr.ArchitectureTests/Estr.ArchitectureTests.csproj",
            "<Project><ItemGroup><ProjectReference Update=\"..\\..\\eng\\Estr.Analyzers\\Estr.Analyzers.csproj\" ReferenceOutputAssembly=\"true\" /></ItemGroup></Project>"));
        Assert.Empty(Violations(".github/workflows/ci.yml", "      - run: dotnet build Estr.sln -warnaserror -p:EnableWindowsTargeting=true"));
    }

    [Fact]
    public void FF02_the_reflection_list_may_disable_only_the_one_explicit_rule()
    {
        Assert.Empty(Violations(Reflection, "#pragma warning disable ESTR0002\nprivate static readonly int X = 1;\n#pragma warning restore ESTR0002"));
        Assert.NotEmpty(Violations(Reflection, "#pragma warning disable\nint x;"));
        Assert.NotEmpty(Violations(Reflection, "#pragma warning disable ESTR0001"));
        Assert.NotEmpty(Violations("tests/Estr.ArchitectureTests/OtherTests.cs", "#pragma warning disable ESTR0002"));
    }

    // ---- the detectors ----

    /// <summary>Every way the text of one repository file turns an ESTR rule off, hides a file from it, or weakens the analyzers in general.</summary>
    private static List<string> Violations(string relative, string text)
    {
        var found = new List<string>();
        var name = Path.GetFileName(relative);
        if (relative.EndsWith(".cs", StringComparison.Ordinal))
        {
            found.AddRange(SourceViolations(relative, text));
        }
        else if (IsWorkflow(relative))
        {
            found.AddRange(WorkflowViolations(text));
        }
        else if (IsConfig(name))
        {
            found.AddRange(ConfigViolations(text));
        }
        else if (IsBuildFile(name))
        {
            found.AddRange(BuildFileViolations(relative, text));
        }

        return found;
    }

    /// <summary>Real directives, attributes and comments, found by parsing, so that the same words inside a string (test data) are never mistaken for a bypass.</summary>
    private static List<string> SourceViolations(string relative, string text)
    {
        var found = new List<string>();
        var root = CSharpSyntaxTree.ParseText(JoinContinuedPragmas(text)).GetRoot();
        foreach (var trivia in root.DescendantTrivia(descendIntoTrivia: true))
        {
            if (trivia.GetStructure() is PragmaWarningDirectiveTriviaSyntax { DisableOrRestoreKeyword.RawKind: (int)SyntaxKind.DisableKeyword } pragma)
            {
                found.AddRange(PragmaViolations(relative, pragma));
            }
            else if (trivia.IsKind(SyntaxKind.SingleLineCommentTrivia) || trivia.IsKind(SyntaxKind.MultiLineCommentTrivia))
            {
                if (AutoGeneratedHeader().IsMatch(trivia.ToString()))
                {
                    found.Add("auto-generated comment marker");
                }
            }
        }

        foreach (var attribute in root.DescendantNodes().OfType<AttributeSyntax>())
        {
            found.AddRange(AttributeViolations(attribute));
        }

        return found;
    }

    private static IEnumerable<string> PragmaViolations(string relative, PragmaWarningDirectiveTriviaSyntax pragma)
    {
        if (pragma.ErrorCodes.Count == 0)
        {
            yield return "a bare '#pragma warning disable' switches every warning off";
            yield break;
        }

        var codes = pragma.ErrorCodes.Select(c => c.ToString().Trim()).ToList();
        var estr = codes.Where(c => c.StartsWith("ESTR", StringComparison.Ordinal)).ToList();
        var allowed = string.Equals(relative, Reflection, StringComparison.Ordinal) && estr.SequenceEqual(["ESTR0002"], StringComparer.Ordinal);
        if (estr.Count > 0 && !allowed)
        {
            yield return "#pragma warning disable of an ESTR rule (only the reflection list may lift ESTR0002, and nothing else)";
        }
    }

    private static IEnumerable<string> AttributeViolations(AttributeSyntax attribute)
    {
        var name = attribute.Name.ToString().Split('.').Last().Replace("Attribute", string.Empty, StringComparison.Ordinal);
        if (name == "SuppressMessage" && SuppressedEstr().IsMatch(attribute.ArgumentList?.ToString() ?? string.Empty))
        {
            yield return "SuppressMessage of an ESTR rule or of the Estr.Money category";
        }

        if (name is "GeneratedCode" or "CompilerGenerated")
        {
            yield return $"[{name}] marks code as generated";
        }
    }

    private static List<string> ConfigViolations(string text)
    {
        var found = new List<string>();
        if (Regex.IsMatch(text, @"ESTR000[0-9]", RegexOptions.CultureInvariant))
        {
            found.Add("an ESTR rule appears in an editorconfig or globalconfig");
        }

        if (Regex.IsMatch(text, @"generated_code\s*=", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase))
        {
            found.Add("generated_code in a config declares files generated");
        }

        if (Regex.IsMatch(text, @"dotnet_analyzer_diagnostic|Estr\.Money", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase))
        {
            found.Add("a severity setting for all analyzers or for the Estr.Money category");
        }

        return found;
    }

    private static List<string> BuildFileViolations(string relative, string text)
    {
        var found = new List<string>();
        var body = XmlComment().Replace(text, string.Empty);
        var estr = Regex.Matches(body, @"ESTR000[0-9]", RegexOptions.CultureInvariant);
        var wiring = relative == AnalyzersProps ? WarningsAsErrorsWiring().Count(body) : 0;
        if (estr.Count > wiring * 2)
        {
            found.Add("an ESTR rule appears in a build file (only the WarningsAsErrors line of eng/analyzers.props may name them)");
        }

        if (Regex.IsMatch(body, @"<NoWarn>[^<]*\$\((?!NoWarn\))", RegexOptions.CultureInvariant))
        {
            found.Add("NoWarn reached through another property");
        }

        if (Regex.IsMatch(body, @"<WarningsNotAsErrors>", RegexOptions.CultureInvariant))
        {
            found.Add("WarningsNotAsErrors");
        }

        if (Regex.IsMatch(body, @"<RunAnalyzers(DuringBuild|DuringLiveAnalysis)?>\s*false", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase))
        {
            found.Add("RunAnalyzers switched off");
        }

        if (Regex.IsMatch(body, @"<Analyzer\s+Remove=|<ProjectReference\s+Remove=""[^""]*Estr\.Analyzers", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase))
        {
            found.Add("the analyzers removed from the compilation");
        }

        foreach (Match reference in Regex.Matches(body, @"<ProjectReference\b[^>]*Estr\.Analyzers[^>]*>", RegexOptions.CultureInvariant | RegexOptions.Singleline))
        {
            var condition = Regex.Match(reference.Value, @"Condition=""([^""]*)""", RegexOptions.CultureInvariant);
            if (condition.Success && condition.Groups[1].Value != "'$(MSBuildProjectName)' != 'Estr.Analyzers'")
            {
                found.Add("a Condition on the analyzer project reference other than the one that keeps the analyzer project from referencing itself");
            }
        }

        return found;
    }

    private static List<string> WorkflowViolations(string text)
    {
        var found = new List<string>();
        foreach (var pattern in WorkflowPatterns)
        {
            if (Regex.IsMatch(text, pattern, RegexOptions.CultureInvariant | RegexOptions.IgnoreCase))
            {
                found.Add($"workflow mentions '{pattern}'");
            }
        }

        return found;
    }

    /// <summary>A #pragma warning disable list may be split over several lines with trailing commas; join them so one scan sees the whole list.</summary>
    private static string JoinContinuedPragmas(string text) =>
        Regex.Replace(text, @",[ \t]*\r?\n[ \t]*", ", ", RegexOptions.CultureInvariant);

    private static bool IsWorkflow(string relative) =>
        relative.StartsWith(".github/workflows/", StringComparison.Ordinal) && (relative.EndsWith(".yml", StringComparison.Ordinal) || relative.EndsWith(".yaml", StringComparison.Ordinal));

    private static bool IsConfig(string name) =>
        name.EndsWith(".editorconfig", StringComparison.Ordinal) || name.EndsWith(".globalconfig", StringComparison.Ordinal);

    private static bool IsBuildFile(string name) =>
        name.EndsWith(".props", StringComparison.Ordinal) || name.EndsWith(".targets", StringComparison.Ordinal) || name.EndsWith(".csproj", StringComparison.Ordinal)
        || name.StartsWith("Directory.Build.", StringComparison.Ordinal) || name.EndsWith(".rsp", StringComparison.Ordinal);

    // ---- the repository ----

    private static IEnumerable<(string Path, string Relative)> RepositoryFiles(string root) =>
        Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Select(f => (Path: f, Relative: System.IO.Path.GetRelativePath(root, f).Replace('\\', '/')))
            .Where(f => !f.Relative.Split('/').SkipLast(1).Any(d => ExcludedDirectories.Contains(d, StringComparer.Ordinal)))
            .Where(f => f.Relative.EndsWith(".cs", StringComparison.Ordinal) || IsWorkflow(f.Relative) || IsConfig(System.IO.Path.GetFileName(f.Relative)) || IsBuildFile(System.IO.Path.GetFileName(f.Relative)));

    private static IEnumerable<string> ProjectDirectories(string root) =>
        ProjectRoots.Select(d => Path.Combine(root, d)).Where(Directory.Exists)
            .SelectMany(d => Directory.EnumerateFiles(d, "*.csproj", SearchOption.AllDirectories))
            .Where(p => !p.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Select(p => Path.GetDirectoryName(p)!);

    private static IEnumerable<string> SourceFiles(string projectDirectory) =>
        Directory.EnumerateFiles(projectDirectory, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Split(Path.DirectorySeparatorChar).Any(d => d is "bin" or "obj"));

    private const string GlobalUsings =
        "global using System; global using System.Collections.Generic; global using System.IO; global using System.Linq; global using System.Net.Http; global using System.Threading; global using System.Threading.Tasks; global using Xunit;";

    private static async Task<ImmutableArray<Diagnostic>> Analyze(IReadOnlyList<SyntaxTree> trees, IReadOnlyList<MetadataReference> references)
    {
        var compilation = CSharpCompilation.Create("Policy", trees, references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable, allowUnsafe: true));
        var options = new AnalyzerOptions([], new EverythingIsGenerated());
        var all = await compilation.WithAnalyzers([new FloatingPointAnalyzer(), new DefaultMoneyAnalyzer()], options).GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);
        return all;
    }

    [GeneratedRegex(@"<auto-?generated", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex AutoGeneratedHeader();

    [GeneratedRegex(@"ESTR000[0-9]|Estr[.]Money", RegexOptions.CultureInvariant)]
    private static partial Regex SuppressedEstr();

    [GeneratedRegex(@"<!--.*?-->", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex XmlComment();

    [GeneratedRegex(@"<WarningsAsErrors>\$\(WarningsAsErrors\);RS0030;ESTR0001;ESTR0002</WarningsAsErrors>", RegexOptions.CultureInvariant)]
    private static partial Regex WarningsAsErrorsWiring();
}
