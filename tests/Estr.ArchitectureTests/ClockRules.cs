using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Estr.ArchitectureTests;

internal static class ClockRules
{
    private static readonly MetadataReference CoreLibrary = MetadataReference.CreateFromFile(typeof(DateTime).Assembly.Location);
    private static readonly SyntaxTree ImplicitUsings = CSharpSyntaxTree.ParseText("global using System;");

    // Bind the property to distinguish BCL clock reads from strings, comments, and similarly named members.
    public static IEnumerable<string> Violations(IEnumerable<SyntaxTree> sources)
    {
        var compilation = CSharpCompilation.Create("ClockScan", sources.Prepend(ImplicitUsings), [CoreLibrary]);
        var dateTimeOffset = compilation.GetTypeByMetadataName("System.DateTimeOffset");
        foreach (var tree in compilation.SyntaxTrees.Skip(1))
        {
            var model = compilation.GetSemanticModel(tree);
            foreach (var name in tree.GetRoot().DescendantNodes().OfType<IdentifierNameSyntax>())
            {
                var member = name.Identifier.ValueText;
                if (member is not ("Now" or "UtcNow" or "Today")
                    || model.GetSymbolInfo(name).Symbol is not IPropertySymbol { IsStatic: true } property)
                {
                    continue;
                }

                var type = property.ContainingType;
                if (type.SpecialType == SpecialType.System_DateTime
                    || (member != "Today" && SymbolEqualityComparer.Default.Equals(type, dateTimeOffset)))
                {
                    var line = name.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                    yield return $"{tree.FilePath}:{line}: {type.Name}.{member}; use TimeProvider.";
                }
            }
        }
    }
}
