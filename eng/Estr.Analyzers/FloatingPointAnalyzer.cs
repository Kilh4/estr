using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Estr.Analyzers;

/// <summary>
/// ESTR0002 (FF-02 body scan): binary floating point is never used for an amount, a quantity, a price or a rate (AGENTS.md, constitution 2).
/// Generated code is analysed too (a file cannot opt out with an auto-generated header, [GeneratedCode] or generated_code = true).
/// <para>Flagged:</para>
/// <list type="bullet">
/// <item>the keywords <c>double</c> and <c>float</c> wherever a type may be written (declarations, locals, casts, generic arguments, typeof, lambdas, patterns, nullable forms);</item>
/// <item>a name that binds to System.Double, System.Single or System.Half (<c>Half</c>, <c>System.Double</c>, an alias and every use of it, and <c>var</c> that infers one of them);</item>
/// <item>the floating System.Numerics types (Vector2/3/4, Quaternion, Complex, Plane, Matrix3x2, Matrix4x4);</item>
/// <item>floating literals (<c>1.5</c>, <c>1e3</c>, <c>2f</c>, <c>3d</c>); decimal literals (<c>1.5m</c>) are fine;</item>
/// <item>a member of another type that yields one (<c>Math.Sqrt(x)</c>, <c>ts.TotalSeconds</c>, <c>Math.PI</c>), a method group that returns or takes one (<c>Func&lt;decimal, decimal&gt; f = Math.Abs</c> bound to a floating overload), and an <c>out _</c> discard of one;</item>
/// <item><c>TypeCode.Double</c> and <c>TypeCode.Single</c>;</item>
/// <item><c>dynamic</c>, outright: a dynamic value can hold a double without ever naming the type, so the rule could not see it.</item>
/// </list>
/// <para>Deliberately not flagged: an integral argument converted implicitly to double by an overload is exact and names no floating type
/// (the result of such a call is still flagged); comments and strings are not code.</para>
/// </summary>
[DiagnosticAnalyzer(Microsoft.CodeAnalysis.LanguageNames.CSharp)]
public sealed class FloatingPointAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "ESTR0002";

    private static readonly ImmutableHashSet<string> NumericsFloatTypes = ImmutableHashSet.Create(
        "Vector2", "Vector3", "Vector4", "Quaternion", "Complex", "Plane", "Matrix3x2", "Matrix4x4");

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        "Floating point and dynamic are forbidden",
        "{0}",
        "Estr.Money",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "AGENTS.md hard rule: never double, float or Half (also System.Numerics float types, TypeCode.Double/Single) and never dynamic, which hides them. "
            + "Implicit integral-to-double argument conversions are exact and not flagged; their floating results are. No exemption: any suppression of ESTR0002 in src fails FF-02.");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(CheckKeyword, SyntaxKind.PredefinedType);
        context.RegisterSyntaxNodeAction(CheckName, SyntaxKind.IdentifierName);
        context.RegisterSyntaxNodeAction(CheckLiteral, SyntaxKind.NumericLiteralExpression);
        context.RegisterOperationAction(CheckMember, OperationKind.Invocation, OperationKind.PropertyReference, OperationKind.FieldReference);
        context.RegisterOperationAction(CheckMethodGroup, OperationKind.MethodReference);
        context.RegisterOperationAction(CheckDiscard, OperationKind.Discard);
    }

    private static bool IsFloating(ITypeSymbol? type) => type switch
    {
        null => false,
        { SpecialType: SpecialType.System_Double or SpecialType.System_Single } => true,
        INamedTypeSymbol { Name: "Half", ContainingNamespace: { Name: "System", ContainingNamespace.IsGlobalNamespace: true } } => true,
        INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } n => IsFloating(n.TypeArguments[0]),
        _ => false,
    };

    private static bool IsNumericsFloat(ITypeSymbol? type) =>
        type is INamedTypeSymbol { ContainingNamespace: { Name: "Numerics", ContainingNamespace: { Name: "System", ContainingNamespace.IsGlobalNamespace: true } } } named
        && NumericsFloatTypes.Contains(named.Name);

    private static string Floating(string what) =>
        what + " is binary floating point. Money, quantity, price and rate are decimal (Money, Quantity); use decimal.";

    private static void Report(SyntaxNodeAnalysisContext context, SyntaxNode node, string message) =>
        context.ReportDiagnostic(Diagnostic.Create(Rule, node.GetLocation(), message));

    private static void CheckKeyword(SyntaxNodeAnalysisContext context)
    {
        var node = (PredefinedTypeSyntax)context.Node;
        if (node.Keyword.IsKind(SyntaxKind.DoubleKeyword) || node.Keyword.IsKind(SyntaxKind.FloatKeyword))
        {
            Report(context, node, Floating("'" + node.Keyword.Text + "'"));
        }
    }

    private static void CheckName(SyntaxNodeAnalysisContext context)
    {
        var node = (IdentifierNameSyntax)context.Node;
        if (node.Parent is NameColonSyntax or NameEqualsSyntax)
        {
            return;
        }

        var symbol = context.SemanticModel.GetSymbolInfo(node, context.CancellationToken).Symbol;
        if (symbol is IDynamicTypeSymbol)
        {
            Report(context, node, "'dynamic' is banned: a dynamic value can hold a double without ever naming the type, so ESTR0002 could not see it. Use a concrete type.");
        }
        else if (symbol is INamedTypeSymbol type && IsFloating(type))
        {
            Report(context, node, Floating(node.IsVar ? "'var' inferred as " + type.Name : "'" + node.Identifier.Text + "'"));
        }
        else if (symbol is INamedTypeSymbol numerics && IsNumericsFloat(numerics))
        {
            Report(context, node, Floating("System.Numerics." + numerics.Name));
        }
    }

    private static void CheckLiteral(SyntaxNodeAnalysisContext context)
    {
        var node = (LiteralExpressionSyntax)context.Node;
        if (node.Token.Value is double or float)
        {
            Report(context, node, Floating("literal " + node.Token.Text));
        }
    }

    private static void CheckMember(OperationAnalysisContext context)
    {
        var member = context.Operation switch
        {
            IInvocationOperation i => (ISymbol)i.TargetMethod,
            IPropertyReferenceOperation p => p.Property,
            IFieldReferenceOperation f => f.Field,
            _ => null,
        };
        if (member is null || context.Operation.IsImplicit)
        {
            return;
        }

        if (member is IFieldSymbol { ContainingType: { Name: "TypeCode", ContainingNamespace: { Name: "System", ContainingNamespace.IsGlobalNamespace: true } }, Name: "Double" or "Single" })
        {
            context.ReportDiagnostic(Diagnostic.Create(Rule, context.Operation.Syntax.GetLocation(), Floating("TypeCode." + member.Name)));
        }
        else if (IsFloating(context.Operation.Type) && !IsFloating(member.ContainingType))
        {
            // A member of double/float/Half itself (double.Parse, float.NaN) is already reported by the type name that was written.
            context.ReportDiagnostic(Diagnostic.Create(Rule, context.Operation.Syntax.GetLocation(), Floating("member '" + member.Name + "' of type " + context.Operation.Type!.Name)));
        }
    }

    private static void CheckMethodGroup(OperationAnalysisContext context)
    {
        var reference = (IMethodReferenceOperation)context.Operation;
        var method = reference.Method;
        var floating = IsFloating(method.ReturnType) || method.Parameters.Any(p => IsFloating(p.Type));
        if (floating && !IsFloating(method.ContainingType) && !reference.IsImplicit)
        {
            context.ReportDiagnostic(Diagnostic.Create(Rule, reference.Syntax.GetLocation(), Floating("method group '" + method.Name + "'")));
        }
    }

    private static void CheckDiscard(OperationAnalysisContext context)
    {
        var discard = (IDiscardOperation)context.Operation;
        if (IsFloating(discard.Type) && !discard.IsImplicit && discard.Syntax is IdentifierNameSyntax)
        {
            context.ReportDiagnostic(Diagnostic.Create(Rule, discard.Syntax.GetLocation(), Floating("discard '_' of type " + discard.Type!.Name)));
        }
    }
}
