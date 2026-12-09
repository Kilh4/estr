using System.Diagnostics.CodeAnalysis;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Estr.ArchitectureTests;

/// <summary>An .editorconfig that declares every file generated (generated_code = true), the way a hand-written file could try to escape an analyzer.</summary>
internal sealed class EverythingIsGenerated : AnalyzerConfigOptionsProvider
{
    private static readonly Options Generated = new();

    public override AnalyzerConfigOptions GlobalOptions => Generated;

    public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => Generated;

    public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => Generated;

    private sealed class Options : AnalyzerConfigOptions
    {
        public override bool TryGetValue(string key, [NotNullWhen(true)] out string? value)
        {
            value = string.Equals(key, "generated_code", StringComparison.Ordinal) ? "true" : null;
            return value is not null;
        }
    }
}
