using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Estr.Analyzers;

/// <summary>
/// ESTR0001: <c>Money</c> is a class, so <c>default(Money)</c> is <c>null</c>, which must never stand for "zero". Flags every
/// <c>default</c> expression typed as Estr.Kernel.Money (<c>default(Money)</c>, the <c>default</c> literal, <c>default!</c>,
/// parameter defaults) and an array of Money created without elements (<c>new Money[n]</c>, all null). An empty array (<c>new Money[0]</c>) holds no null and is allowed.
/// </summary>
[DiagnosticAnalyzer(Microsoft.CodeAnalysis.LanguageNames.CSharp)]
public sealed class DefaultMoneyAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "ESTR0001";

    private const string MoneyMetadataName = "Estr.Kernel.Money";

    private static readonly DiagnosticDescriptor DefaultRule = new(
        DiagnosticId,
        "Money has no default value",
        "{0} produces null, never a Money of zero. Use Money.Zero(currency) or Money.Of(amount, currency).",
        "Estr.Money",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "AGENTS.md: no default(Money). Money is a class; default is null, not zero of an unknown currency.");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(DefaultRule);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            var money = start.Compilation.GetTypeByMetadataName(MoneyMetadataName);
            if (money is null)
            {
                return;
            }

            start.RegisterOperationAction(c => CheckDefault(c, money), OperationKind.DefaultValue);
            start.RegisterOperationAction(c => CheckArray(c, money), OperationKind.ArrayCreation);
        });
    }

    private static void CheckDefault(OperationAnalysisContext context, INamedTypeSymbol money)
    {
        if (SymbolEqualityComparer.Default.Equals(context.Operation.Type, money))
        {
            context.ReportDiagnostic(Diagnostic.Create(DefaultRule, context.Operation.Syntax.GetLocation(), "default of type Money"));
        }
    }

    private static bool IsConstantZero(IOperation size) => size.ConstantValue is { HasValue: true, Value: 0 };

    private static void CheckArray(OperationAnalysisContext context, INamedTypeSymbol money)
    {
        var array = (IArrayCreationOperation)context.Operation;
        if (array.Initializer is null
            && !array.DimensionSizes.Any(IsConstantZero)
            && array.Type is IArrayTypeSymbol type
            && SymbolEqualityComparer.Default.Equals(type.ElementType, money))
        {
            context.ReportDiagnostic(Diagnostic.Create(DefaultRule, array.Syntax.GetLocation(), "new Money[n] without elements"));
        }
    }
}
