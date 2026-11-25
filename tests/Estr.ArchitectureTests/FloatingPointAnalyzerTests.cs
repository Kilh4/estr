using System.Collections.Immutable;
using Estr.Analyzers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Estr.ArchitectureTests;

/// <summary>FF-02 body scan: ESTR0002 flags every use of binary floating point and nothing else. Snippets are compiled with the real analyzer.</summary>
public sealed class FloatingPointAnalyzerTests
{
    private const string Usings = "using System;\nusing System.Collections.Generic;\n";

    private static readonly IReadOnlyList<MetadataReference> References = BuildReferences();

    [Theory]
    [InlineData("class C { double F; }")]
    [InlineData("class C { float F; }")]
    [InlineData("class C { double? F; }")]
    [InlineData("class C { Half F; }")]
    [InlineData("class C { System.Half F; }")]
    [InlineData("class C { Double F; }")]
    [InlineData("class C { Single F; }")]
    [InlineData("class C { System.Double F; }")]
    [InlineData("class C { System.Single F; }")]
    [InlineData("class C { Nullable<Double> F; }")]
    [InlineData("class C { double[] F; }")]
    [InlineData("class C { double P { get; set; } }")]
    [InlineData("class C { decimal F(double a) => 0m; }")]
    [InlineData("class C { double F() => default; }")]
    [InlineData("class C { void F() { double r = default; } }")]
    [InlineData("class C { void F(object o) { var d = (double)o; } }")]
    [InlineData("class C { void F(object o) { var d = o as float?; } }")]
    [InlineData("class C { void F() { var l = new List<double>(); } }")]
    [InlineData("class C { void F() { var t = typeof(float); } }")]
    [InlineData("class C { void F() { var t = typeof(Half); } }")]
    [InlineData("class C { void F() { Func<double, decimal> f = x => 0m; } }")]
    [InlineData("class C { void F() { Func<double, decimal> f = (double x) => 0m; } }")]
    [InlineData("class C { bool F(object o) => o is double; }")]
    [InlineData("class C { bool F(object o) => o is double d && d == d; }")]
    [InlineData("class C { string F(object o) => o switch { float => \"a\", _ => \"b\" }; }")]
    [InlineData("class C { void F(object o) { switch (o) { case double d: break; } } }")]
    [InlineData("class C { void F() { var d = double.Parse(\"1\"); } }")]
    [InlineData("class C { void F() { var d = Double.Parse(\"1\"); } }")]
    [InlineData("class C { void F() { var x = Math.Sqrt(4); } }")]
    [InlineData("class C { void F(TimeSpan t) { var x = t.TotalSeconds; } }")]
    [InlineData("class C { void F() { var x = Math.PI; } }")]
    [InlineData("class C { void F() { foreach (var x in new[] { 1d }) { } } }")]
    [InlineData("class C { void F() { var (a, b) = (1, 2f); } }")]
    [InlineData("class C { void F() { Func<float> f = () => 0; } }")]
    [InlineData("class C { void F() { M(out var x); } void M(out double x) { x = 0; } }")]
    [InlineData("class C { object F() => new { A = 1.5 }; }")]
    [InlineData("class C { void F() { var f = Math.Sqrt; } }")]
    [InlineData("class C { void F(Delegate d) { F(Math.Sqrt); } }")]
    [InlineData("class C { void F() { double.TryParse(\"1\", out _); } }")]
    [InlineData("class C { void F() { _ = Math.Sqrt(2m == 2m ? 1 : 2); } }")]
    [InlineData("class C { bool F(object o) => Type.GetTypeCode(o.GetType()) == TypeCode.Double; }")]
    [InlineData("class C { bool F(object o) => Type.GetTypeCode(o.GetType()) == TypeCode.Single; }")]
    [InlineData("class C { bool F(Type t) => t == typeof(double); }")]
    [InlineData("class C { dynamic F; }")]
    [InlineData("class C { void F(object o) { dynamic d = o; } }")]
    [InlineData("class C { dynamic F() => 1; }")]
    [InlineData("class C { System.Numerics.Vector2 F; }")]
    [InlineData("using System.Numerics;\nclass C { Vector3 A; Vector4 B; Quaternion Q; Complex Z; Plane P; Matrix3x2 M; Matrix4x4 N; }")]
    public async Task Floating_point_is_an_error(string code)
    {
        var result = await Analyze(code);
        Assert.NotEmpty(result.Diagnostics);
        Assert.All(result.Diagnostics, d =>
        {
            Assert.Equal("ESTR0002", d.Id);
            Assert.Equal(DiagnosticSeverity.Error, d.Severity);
        });
    }

    [Theory]
    [InlineData("class C { object F = 1.5; }", "1.5")]
    [InlineData("class C { object F = 1e3; }", "1e3")]
    [InlineData("class C { object F = 1E-3; }", "1E-3")]
    [InlineData("class C { object F = 2f; }", "2f")]
    [InlineData("class C { object F = 2F; }", "2F")]
    [InlineData("class C { object F = 3d; }", "3d")]
    [InlineData("class C { object F = 3D; }", "3D")]
    [InlineData("class C { object F = .5; }", ".5")]
    [InlineData("class C { object F = 1_000.25; }", "1_000.25")]
    [InlineData("class C { object F = 1.5f; }", "1.5f")]
    public async Task A_floating_literal_is_flagged_alone(string code, string literal) =>
        Assert.Equal([literal], (await Analyze(code)).Flagged);

    [Theory]
    [InlineData("class C { decimal D = 1.5m; }")]
    [InlineData("class C { decimal D = 1m; }")]
    [InlineData("class C { decimal D = 1e3m; }")]
    [InlineData("class C { decimal D = 1.5M; }")]
    [InlineData("class C { decimal D = .5m; }")]
    [InlineData("class C { int I = 1; long L = 1L; uint U = 1u; ulong V = 1ul; }")]
    [InlineData("class C { int I = 0x1F; int J = 0b101; int K = 1_000; int E = 0xE3; int F = 0xFD; }")]
    [InlineData("class C { decimal F(decimal a, decimal r) => decimal.Round(a * r, 2); }")]
    [InlineData("class C { decimal F(int n) => n; }")]
    [InlineData("class C { string S = \"double float Half 1.5 2f\"; }")]
    [InlineData("class C { string S = @\"double\"; string T = $\"float {1}\"; string U = \"\"\"Half\"\"\"; }")]
    [InlineData("class C { char C1 = 'd'; }")]
    [InlineData("class C { /* double */ int I; // float\n /// <summary>Half 1.5</summary>\n int J; }")]
    [InlineData("class C { void F() { var Double = 1; var Half = 2; var x = Double + Half; } }")]
    [InlineData("class C { int Half; int Float; int Doubled; int double_; }")]
    [InlineData("class C { void ToDouble() { } void F() { ToDouble(); } }")]
    [InlineData("class C { void F() { var x = Convert.ToDecimal(\"1\"); var s = nameof(Math.Round); } }")]
    [InlineData("class Half { } class C { Half H = new Half(); }")]
    [InlineData("class C { void F() { var n = Math.Max(1, 2); var t = TimeSpan.FromTicks(1); var z = 3m.CompareTo(4m); } }")]
    public async Task Everything_else_is_not_flagged(string code) =>
        Assert.Empty((await Analyze(code)).Diagnostics);

    /// <summary>The archive's self-test sample: the comment and the string are not code, the four real uses are.</summary>
    [Fact]
    public async Task The_archive_sample_flags_exactly_the_real_uses()
    {
        const string code = "class X { decimal F(decimal a){ double r=0.15; /* double */ var s=\"float\"; return (decimal)((float)a*(float)r);} }";
        Assert.Equal(["double", "0.15", "float", "float"], (await Analyze(code)).Flagged);
    }

    [Fact]
    public async Task An_alias_to_a_floating_type_is_flagged_at_the_definition_and_at_every_use()
    {
        const string code = "using D = System.Double;\nclass C { D F; void G() { D x = default; } }";
        Assert.Equal(["Double", "D", "D"], (await Analyze(code, withUsings: false)).Flagged);
    }

    [Fact]
    public async Task A_var_that_infers_a_floating_type_is_flagged_and_other_vars_are_not()
    {
        Assert.Empty((await Analyze("class C { void F() { var x = 1 + 2; var y = x; var z = 1m; } }")).Diagnostics);
        var inferred = await Analyze("class C { void F(double d) { var x = d; } }");
        Assert.Equal(["double", "var"], inferred.Flagged);
    }

    [Theory]
    [InlineData("[System.CodeDom.Compiler.GeneratedCode(\"t\", \"1\")] class C { double F = 1.5; }")]
    [InlineData("[System.CodeDom.Compiler.GeneratedCode(\"t\", \"1\")] partial class C { } partial class C { float F; }")]
    [InlineData("// <auto-generated>\n// by a tool\n// </auto-generated>\nclass D { float F = 1f; }")]
    [InlineData("// <auto-generated/>\nclass D { System.Half H; }")]
    [InlineData("/* <autogenerated> */\nclass D { dynamic H; }")]
    [InlineData("[System.Runtime.CompilerServices.CompilerGenerated] class D { double X; }")]
    public async Task Generated_code_is_analysed_too_so_no_marker_can_hide_a_floating_point(string code)
    {
        var result = await Analyze(code, withUsings: false);
        Assert.NotEmpty(result.Diagnostics);
        Assert.All(result.Diagnostics, d => Assert.Equal("ESTR0002", d.Id));
    }

    [Fact]
    public async Task An_editorconfig_that_declares_a_file_generated_does_not_hide_it() =>
        Assert.NotEmpty((await Analyze("class C { double F = 1.5; }", configOptions: new EverythingIsGenerated())).Diagnostics);

    [Fact]
    public async Task A_method_group_discard_and_type_code_are_flagged_at_their_own_text()
    {
        Assert.Equal(["Math.Sqrt"], (await Analyze("class C { void F() { var f = Math.Sqrt; } }")).Flagged);
        Assert.Equal(["TypeCode.Double"], (await Analyze("class C { object F = TypeCode.Double; }")).Flagged);
        Assert.Equal(["TypeCode.Single"], (await Analyze("class C { object F = TypeCode.Single; }")).Flagged);
        Assert.Equal(["Math.Sqrt(2)"], (await Analyze("class C { void F() { object x = Math.Sqrt(2); } }")).Flagged);
    }

    [Fact]
    public async Task An_integral_argument_converted_to_double_is_exact_and_not_flagged_but_the_floating_result_is()
    {
        // The argument 2 is an int; only the call that yields a double is reported. Documented in the rule description.
        var result = await Analyze("class C { void F() { object x = Math.Pow(2, 3); } }");
        Assert.Equal(["Math.Pow(2, 3)"], result.Flagged);
        Assert.Contains("integral", Assert.Single(new FloatingPointAnalyzer().SupportedDiagnostics).Description.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Dynamic_has_its_own_message()
    {
        var message = (await Analyze("class C { dynamic F; }")).Diagnostics.Single().GetMessage(System.Globalization.CultureInfo.InvariantCulture);
        Assert.Contains("'dynamic' is banned", message, StringComparison.Ordinal);
        Assert.DoesNotContain("use decimal", message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_diagnostic_is_an_error_with_an_actionable_message()
    {
        var rule = Assert.Single(new FloatingPointAnalyzer().SupportedDiagnostics);
        Assert.Equal("ESTR0002", rule.Id);
        Assert.Equal(DiagnosticSeverity.Error, rule.DefaultSeverity);
        Assert.True(rule.IsEnabledByDefault);
        var result = await Analyze("class C { double F; }");
        Assert.Contains("use decimal", result.Diagnostics.Single().GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    private static async Task<Outcome> Analyze(string code, bool withUsings = true, AnalyzerConfigOptionsProvider? configOptions = null)
    {
        var text = withUsings ? Usings + code : code;
        var tree = CSharpSyntaxTree.ParseText(text, new CSharpParseOptions(LanguageVersion.Latest));
        var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable);
        var compilation = CSharpCompilation.Create("Snippet", [tree], References, options);
        var all = await compilation.WithAnalyzers([new FloatingPointAnalyzer()], configOptions is null ? null : new AnalyzerOptions([], configOptions)).GetAnalyzerDiagnosticsAsync();
        // A snippet that does not compile would prove nothing: fail loudly on compiler errors.
        var broken = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
        Assert.True(broken.Count == 0, string.Join("; ", broken.Select(d => d.ToString())));
        return new Outcome(all, text);
    }

    private static List<MetadataReference> BuildReferences()
    {
        var trusted = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? string.Empty).Split(Path.PathSeparator);
        return trusted
            .Where(p => Path.GetFileName(p) is "System.Private.CoreLib.dll" or "System.Runtime.dll" or "System.Collections.dll" or "netstandard.dll" or "System.Runtime.Numerics.dll" or "System.Numerics.Vectors.dll" or "System.Runtime.InteropServices.dll" or "System.Linq.Expressions.dll" or "Microsoft.CSharp.dll")
            .Select(p => (MetadataReference)MetadataReference.CreateFromFile(p))
            .ToList();
    }

    /// <summary>The diagnostics of one snippet and the source text each one points at, in source order.</summary>
    private sealed record Outcome(ImmutableArray<Diagnostic> Diagnostics, string Text)
    {
        public List<string> Flagged => Diagnostics.OrderBy(d => d.Location.SourceSpan.Start)
            .Select(d => Text.Substring(d.Location.SourceSpan.Start, d.Location.SourceSpan.Length)).ToList();
    }
}
