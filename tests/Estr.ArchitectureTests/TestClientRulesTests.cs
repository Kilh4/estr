using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Estr.ArchitectureTests;

/// <summary>
/// FF-27 (defect catalog D81–D90, R69–R71): a test's HTTP client never follows redirects on its own. A client that follows a 302 to a
/// sign-in page and reports its 200 makes a refused request look accepted. Every WebApplicationFactoryClientOptions in tests/ sets
/// AllowAutoRedirect = false, no test calls CreateClient() without options, and every HttpClientHandler or SocketsHttpHandler sets it too.
/// </summary>
public sealed class TestClientRulesTests
{
    public static IEnumerable<string> Violations(string where, string code)
    {
        var root = CSharpSyntaxTree.ParseText(code).GetRoot();
        foreach (var creation in root.DescendantNodes().OfType<BaseObjectCreationExpressionSyntax>())
        {
            var type = creation switch
            {
                ObjectCreationExpressionSyntax o => o.Type.ToString(),
                ImplicitObjectCreationExpressionSyntax i => (i.Parent?.Parent as VariableDeclaratorSyntax)?.Parent is VariableDeclarationSyntax d ? d.Type.ToString() : "",
                _ => "",
            };
            if (type.EndsWith("WebApplicationFactoryClientOptions", StringComparison.Ordinal) || type.EndsWith("HttpClientHandler", StringComparison.Ordinal)
                || type.EndsWith("SocketsHttpHandler", StringComparison.Ordinal))
            {
                var sets = creation.Initializer?.Expressions.OfType<AssignmentExpressionSyntax>()
                    .Any(a => a.Left.ToString() == "AllowAutoRedirect" && a.Right.ToString() == "false") == true;
                if (!sets)
                {
                    yield return $"{where}:{creation.GetLocation().GetLineSpan().StartLinePosition.Line + 1}: {type} without AllowAutoRedirect = false";
                }
            }
        }

        foreach (var call in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            if (call.Expression is MemberAccessExpressionSyntax { Name.Identifier.Text: "CreateClient" } && call.ArgumentList.Arguments.Count == 0)
            {
                yield return $"{where}:{call.GetLocation().GetLineSpan().StartLinePosition.Line + 1}: CreateClient() without options (it follows redirects)";
            }
        }
    }

    [Fact]
    public void FF27_test_http_clients_never_follow_redirects()
    {
        var tests = Path.Combine(EstrAssemblies.RepoRoot, "tests");
        var found = Directory.EnumerateFiles(tests, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Any(d => d is "bin" or "obj"))
            .Where(f => !f.EndsWith(nameof(TestClientRulesTests) + ".cs", StringComparison.Ordinal))
            .SelectMany(f => Violations(Path.GetRelativePath(EstrAssemblies.RepoRoot, f).Replace('\\', '/'), File.ReadAllText(f)))
            .ToList();
        Assert.True(found.Count == 0, string.Join(Environment.NewLine, found));
    }

    [Fact]
    public void FF27_flags_each_form_that_follows_redirects()
    {
        const string bad = """
            class T
            {
                void A(F f) { var c = f.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = null }); }
                void B(F f) { var c = f.CreateClient(); }
                void C() { var h = new HttpClientHandler(); }
                void D() { var h = new SocketsHttpHandler { AllowAutoRedirect = true }; }
            }
            """;
        Assert.Equal(4, Violations("T.cs", bad).Count());
    }

    [Fact]
    public void FF27_accepts_clients_that_do_not_follow_redirects()
    {
        const string good = """
            class T
            {
                void A(F f) { var c = f.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = null }); }
                void C() { var h = new HttpClientHandler { AllowAutoRedirect = false }; }
            }
            """;
        Assert.Empty(Violations("T.cs", good));
    }
}
