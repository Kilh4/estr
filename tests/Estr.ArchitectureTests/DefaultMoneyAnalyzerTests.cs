using System.Collections.Immutable;
using Estr.Analyzers;
using Estr.Kernel;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Estr.ArchitectureTests;

/// <summary>FF-19: ESTR0001 flags every way to obtain a null Money by default, and nothing else. Snippets are compiled against the real Estr.Kernel.</summary>
public sealed class DefaultMoneyAnalyzerTests
{
    private const string Usings = "using Estr.Kernel;\nusing System;\n";

    private static readonly IReadOnlyList<MetadataReference> References = BuildReferences();

    [Theory]
    [InlineData("class C { Money M = default(Money); }")]
    [InlineData("class C { Money M = default; }")]
    [InlineData("class C { Money M = default!; }")]
    [InlineData("class C { void F() { Money m = default; } }")]
    [InlineData("class C { void F() { var m = default(Money); } }")]
    [InlineData("class C { Money F() => default; }")]
    [InlineData("class C { Money F() { return default(Money); } }")]
    [InlineData("class C { void F(Money m = default) { } }")]
    [InlineData("class C { void F(Money? m = default) { } }")]
    [InlineData("class C { Money? M = default; }")]
    [InlineData("class C { Money F(Money? a) => a ?? default!; }")]
    [InlineData("class C { void F() { var a = new Money[3]; } }")]
    [InlineData("class C { void F(int n) { Money[] a = new Money[n]; } }")]
    public async Task A_default_money_is_an_error(string code)
    {
        var diagnostics = await Analyze(code);
        Assert.NotEmpty(diagnostics);
        Assert.All(diagnostics, d =>
        {
            Assert.Equal("ESTR0001", d.Id);
            Assert.Equal(DiagnosticSeverity.Error, d.Severity);
        });
    }

    [Theory]
    [InlineData("class C { Money M = Money.Zero(Currency.Sar); }")]
    [InlineData("class C { Money? M = null; }")]
    [InlineData("class C { void F() { var a = new Money[] { Money.Zero(Currency.Sar) }; } }")]
    [InlineData("class C { void F() { Money[] a = [Money.Zero(Currency.Sar)]; } }")]
    [InlineData("class C { void F() { var a = new Money[0]; var b = Array.Empty<Money>(); } }")]
    [InlineData("class C { Quantity Q = default; Quantity R = default(Quantity); }")]
    [InlineData("class C { int I = default; string? S = default; decimal D = default(decimal); }")]
    [InlineData("class C { void F(Currency c = default!) { } }")]
    public async Task Everything_else_is_not_flagged(string code) =>
        Assert.Empty(await Analyze(code));

    [Fact]
    public async Task Generated_code_is_not_analysed() =>
        Assert.Empty(await Analyze("[System.CodeDom.Compiler.GeneratedCode(\"t\", \"1\")] class C { Money M = default!; }"));

    private static async Task<ImmutableArray<Diagnostic>> Analyze(string code)
    {
        var tree = CSharpSyntaxTree.ParseText(Usings + code, new CSharpParseOptions(LanguageVersion.Latest));
        var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable);
        var compilation = CSharpCompilation.Create("Snippet", [tree], References, options);
        var withAnalyzers = compilation.WithAnalyzers([new DefaultMoneyAnalyzer()]);
        var all = await withAnalyzers.GetAnalyzerDiagnosticsAsync();
        // A snippet that does not compile would prove nothing: fail loudly on compiler errors.
        var broken = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
        Assert.True(broken.Count == 0, string.Join("; ", broken.Select(d => d.ToString())));
        return all;
    }

    private static List<MetadataReference> BuildReferences()
    {
        var trusted = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? string.Empty).Split(Path.PathSeparator);
        var refs = trusted
            .Where(p => Path.GetFileName(p) is "System.Private.CoreLib.dll" or "System.Runtime.dll" or "System.Collections.dll" or "netstandard.dll")
            .Select(p => (MetadataReference)MetadataReference.CreateFromFile(p))
            .ToList();
        refs.Add(MetadataReference.CreateFromFile(typeof(Money).Assembly.Location));
        return refs;
    }
}
