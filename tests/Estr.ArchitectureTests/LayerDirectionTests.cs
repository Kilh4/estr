using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Estr.ArchitectureTests;

/// <summary>FF-23 on every module (<see cref="LayerDirection"/>), and its self-tests on compiled snippets that prove each rule fires, including the async-lambda case FF-03 missed.</summary>
public sealed class LayerDirectionTests
{
    public static TheoryData<string> Modules()
    {
        var data = new TheoryData<string>();
        foreach (var m in EstrAssemblies.Modules)
        {
            data.Add(EstrAssemblies.Name(m));
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Modules))]
    public void FF23_layers_point_inward_in_every_module_including_compiler_generated_code(string module)
    {
        var assembly = EstrAssemblies.All.Single(a => EstrAssemblies.Name(a) == module);
        using var definition = Mono.Cecil.ModuleDefinition.ReadModule(assembly.Location);
        Assert.Empty(LayerDirection.Violations(definition, module));
    }

    [Fact]
    public void FF23_sees_every_module()
    {
        Assert.True(EstrAssemblies.Modules.Count() >= 7, "expected the seven platform modules to be loaded");
    }

    // ---- self-tests: each forbidden direction fires, the allowed ones do not ----

    private const string Layers = """
        namespace Estr.Fake.Domain { public sealed class Rule { } }
        namespace Estr.Fake.Application { public sealed class UseCase { } public interface IStore { } }
        namespace Estr.Fake.Infrastructure { public sealed class Store : Estr.Fake.Application.IStore { } }
        namespace Estr.Fake.Api { public sealed record Answer(int Seq); }
        """;

    [Fact]
    public void FF23_flags_application_building_an_api_type_inside_an_async_lambda()
    {
        // The shape of the 2026-12-03 miss: the reference lives only in the compiler-generated closure and state machine.
        using var bad = Compile(Layers + """
            namespace Estr.Fake.Application
            {
                public sealed class Commands
                {
                    public System.Threading.Tasks.Task<string> Run(System.Func<System.Func<System.Threading.Tasks.Task<string>>, System.Threading.Tasks.Task<string>> unit) =>
                        unit(async () => { await System.Threading.Tasks.Task.Yield(); return new Estr.Fake.Api.Answer(1).ToString(); });
                }
            }
            """);
        var found = LayerDirection.Violations(bad.Module, "Estr.Fake");
        Assert.NotEmpty(found);
        Assert.All(found, v => Assert.StartsWith("Estr.Fake.Application.Commands (Application) -> Estr.Fake.Api.Answer (Api)", v, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Domain", "public Estr.Fake.Application.UseCase? U;", "Application")]
    [InlineData("Domain", "public Estr.Fake.Infrastructure.Store? S;", "Infrastructure")]
    [InlineData("Domain", "public Estr.Fake.Api.Answer? A;", "Api")]
    [InlineData("Application", "public Estr.Fake.Infrastructure.Store? S;", "Infrastructure")]
    [InlineData("Application", "public object M() => new Estr.Fake.Api.Answer(2);", "Api")]
    [InlineData("Infrastructure", "public System.Collections.Generic.List<Estr.Fake.Api.Answer> L = new();", "Api")]
    [InlineData("Api", "public object M() => new Estr.Fake.Infrastructure.Store();", "Infrastructure")]
    public void FF23_flags_each_wrong_direction(string from, string member, string to)
    {
        using var bad = Compile(Layers + $"namespace Estr.Fake.{from} {{ public sealed class Leak {{ {member} }} }}");
        var found = LayerDirection.Violations(bad.Module, "Estr.Fake");
        Assert.Contains(found, v => v.StartsWith($"Estr.Fake.{from}.Leak ({from}) -> ", StringComparison.Ordinal) && v.Contains($"({to}) via", StringComparison.Ordinal));
    }

    [Fact]
    public void FF23_allows_the_inward_directions_and_the_composition_root()
    {
        using var good = Compile(Layers + """
            namespace Estr.Fake.Application { public sealed class Handler { public Estr.Fake.Domain.Rule R = new(); public async System.Threading.Tasks.Task<int> Go() { await System.Threading.Tasks.Task.Yield(); return new Estr.Fake.Domain.Rule().GetHashCode(); } } }
            namespace Estr.Fake.Infrastructure { public sealed class Repo { public Estr.Fake.Application.UseCase U = new(); public Estr.Fake.Domain.Rule R = new(); } }
            namespace Estr.Fake.Api { public sealed class Endpoint { public Estr.Fake.Application.UseCase U = new(); public Estr.Fake.Domain.Rule R = new(); } }
            namespace Estr.Fake { public static class FakeModule { public static object Wire() => new object[] { new Estr.Fake.Infrastructure.Store(), new Estr.Fake.Api.Answer(3) }; } }
            """);
        Assert.Empty(LayerDirection.Violations(good.Module, "Estr.Fake"));
    }

    [Fact]
    public void FF23_does_not_mistake_a_longer_namespace_for_a_layer()
    {
        // Estr.Fake.ApiClient is not Estr.Fake.Api, and Estr.Fake.DomainEvents is not Estr.Fake.Domain.
        Assert.Null(LayerDirection.LayerOf("Estr.Fake.ApiClient", "Estr.Fake"));
        Assert.Null(LayerDirection.LayerOf("Estr.Fake.DomainEvents", "Estr.Fake"));
        Assert.Equal(LayerDirection.Layer.Api, LayerDirection.LayerOf("Estr.Fake.Api.Responses", "Estr.Fake"));
    }

    private sealed class Synthetic(Mono.Cecil.ModuleDefinition module, MemoryStream image) : IDisposable
    {
        public Mono.Cecil.ModuleDefinition Module => module;

        public void Dispose()
        {
            module.Dispose();
            image.Dispose();
        }
    }

    private static readonly Lazy<IReadOnlyList<MetadataReference>> Framework = new(() =>
        ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? string.Empty).Split(Path.PathSeparator)
            .Where(p => Path.GetFileName(p) is { } f && (f.StartsWith("System.", StringComparison.Ordinal) || f is "netstandard.dll" or "mscorlib.dll"))
            .Select(p => (MetadataReference)MetadataReference.CreateFromFile(p))
            .ToList());

    private static Synthetic Compile(string code)
    {
        var compilation = CSharpCompilation.Create("Estr.Synthetic." + Guid.NewGuid().ToString("N"), [CSharpSyntaxTree.ParseText(code)], Framework.Value,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        var image = new MemoryStream();
        var emit = compilation.Emit(image);
        Assert.True(emit.Success, string.Join("; ", emit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
        image.Position = 0;
        return new Synthetic(Mono.Cecil.ModuleDefinition.ReadModule(image, new Mono.Cecil.ReaderParameters(Mono.Cecil.ReadingMode.Immediate)), image);
    }
}
