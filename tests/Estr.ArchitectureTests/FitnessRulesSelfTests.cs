using NetArchTest.Rules;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Estr.ArchitectureTests;

/// <summary>
/// Each fitness function is run on a graph that is deliberately broken, and must fire; and on a sound graph, where it must stay quiet.
/// A rule that cannot fail proves nothing, so a rule that stops failing is caught here, not in production.
/// </summary>
public sealed class FitnessRulesSelfTests
{
    private const string A = "Estr.Platform.A";
    private const string B = "Estr.Platform.B";
    private const string C = "Estr.Platform.C";

    private static AssemblyNode Node(string name, params string[] refs) => new(name, refs);

    private static AssemblyNode Sized(string name, int abstractTypes, int total, params string[] refs) => new(name, refs, abstractTypes, total);

    /// <summary>Kernel, shared blocks, three modules with Contracts that reference only the kernel, a host and a client: breaks no rule.</summary>
    private static List<AssemblyNode> SoundGraph() =>
    [
        Node("Estr.Kernel"),
        Node("Estr.Contracts.Abstractions", "Estr.Kernel"),
        Node("Estr.Application", "Estr.Kernel", "Estr.Contracts.Abstractions"),
        Node("Estr.Persistence", "Estr.Kernel", "Estr.Application"),
        Node("Estr.Web", "Estr.Kernel", "Estr.Application", "Estr.Persistence"),
        Sized(A + ".Contracts", 0, 4, "Estr.Kernel"),
        Sized(B + ".Contracts", 0, 4, "Estr.Kernel", "Estr.Contracts.Abstractions"),
        Sized(A, 4, 10, "Estr.Kernel", "Estr.Application", "Estr.Persistence", A + ".Contracts"),
        Sized(B, 4, 10, "Estr.Kernel", "Estr.Application", A + ".Contracts", B + ".Contracts"),
        Sized(C, 5, 10, "Estr.Kernel", B + ".Contracts"),
        Node("Estr.Api", A, B, C, "Estr.Web"),
        Node("Estr.ApiClient", "Estr.Kernel"),
    ];

    // ---- FF-01 ----

    [Fact]
    public void FF01_finds_a_two_node_cycle() =>
        Assert.Equal([$"{A} -> {B} -> {A}"], FitnessRules.Cycles([Node(A, B), Node(B, A)]));

    [Fact]
    public void FF01_finds_a_longer_cycle_and_a_self_reference()
    {
        var longer = FitnessRules.Cycles([Node(A, B), Node(B, C), Node(C, A)]);
        Assert.Equal([$"{A} -> {B} -> {C} -> {A}"], longer);
        Assert.Equal([$"{A} -> {A}"], FitnessRules.Cycles([Node(A, A)]));
    }

    [Fact]
    public void FF01_finds_a_cycle_hidden_behind_an_acyclic_prefix() =>
        Assert.Equal([$"{B} -> {C} -> {B}"], FitnessRules.Cycles([Node(A, B), Node(B, C), Node(C, B)]));

    [Fact]
    public void FF01_is_quiet_on_an_acyclic_graph_with_a_diamond_and_outside_references()
    {
        Assert.Empty(FitnessRules.Cycles(SoundGraph()));
        Assert.Empty(FitnessRules.Cycles([Node(A, B, C, "System.Something"), Node(B, C), Node(C)]));
    }

    // ---- FF-04 ----

    [Fact]
    public void FF04_flags_a_concrete_stable_module()
    {
        // B is used by A (Ca=1) and uses nothing (Ce=0): I=0. It has no abstractions: A=0. D=1, the zone of pain.
        var metrics = FitnessRules.Metrics([Sized(A, 0, 1, B), Sized(B, 0, 4)]);
        var b = metrics.Single(m => m.Name == B);
        Assert.Equal((1, 0, 0m, 0m, 1m), (b.Ca, b.Ce, b.Instability, b.Abstractness, b.Distance));
        Assert.Equal([B], FitnessRules.DistanceFailures(metrics).Select(m => m.Name));
    }

    [Fact]
    public void FF04_flags_an_abstract_unstable_module()
    {
        // The zone of uselessness: everything abstract and nothing depends on it, yet it depends on others: I=1, A=1, D=1.
        var metrics = FitnessRules.Metrics([Sized(A, 4, 4, B), Sized(B, 0, 2, "Estr.Kernel")]);
        Assert.Contains(A, FitnessRules.DistanceFailures(metrics).Select(m => m.Name));
    }

    [Fact]
    public void FF04_limits_are_exclusive_so_0_4_passes_and_just_above_fails()
    {
        // I=0 and A=0.6 gives D=0.4 exactly: allowed. A=0.5 gives D=0.5: fails. A=0.8 gives D=0.2: allowed, no warning.
        var edge = FitnessRules.Metrics([Sized(A, 0, 1, B), Sized(B, 6, 10)]);
        Assert.Empty(FitnessRules.DistanceFailures(edge));
        Assert.Equal([B], FitnessRules.DistanceWarnings(edge).Select(m => m.Name));
        Assert.Equal([B], FitnessRules.DistanceFailures(FitnessRules.Metrics([Sized(A, 0, 1, B), Sized(B, 5, 10)])).Select(m => m.Name));
        var fine = FitnessRules.Metrics([Sized(A, 0, 1, B), Sized(B, 8, 10)]);
        Assert.Empty(FitnessRules.DistanceFailures(fine));
        Assert.Empty(FitnessRules.DistanceWarnings(fine));
    }

    [Fact]
    public void FF04_a_module_coupled_to_nothing_is_not_applicable_and_does_not_fail()
    {
        // Ca + Ce = 0: instability is undefined. Treating it as I=0 would score a concrete isolated module D=1 and fail it for nothing.
        var metrics = FitnessRules.Metrics([Sized(A, 0, 5)]);
        var m = Assert.Single(metrics);
        Assert.Null(m.Instability);
        Assert.Null(m.Distance);
        Assert.Contains("D=n/a", m.Describe(), StringComparison.Ordinal);
        Assert.Empty(FitnessRules.DistanceFailures(metrics));
        Assert.Empty(FitnessRules.DistanceWarnings(metrics));
    }

    [Fact]
    public void FF04_a_sound_graph_has_no_failure_and_only_modules_are_measured()
    {
        var metrics = FitnessRules.Metrics(SoundGraph());
        Assert.Equal([A, B, C], metrics.Select(m => m.Name));
        Assert.Empty(FitnessRules.DistanceFailures(metrics));
    }

    // ---- FF-03: assembly graph ----

    [Fact]
    public void FF03_flags_a_module_that_references_another_modules_implementation()
    {
        Assert.Equal([$"{A} -> {B}"], FitnessRules.ModuleToModule([Node(A, B), Node(B)]));
        Assert.Equal([$"{A}.Contracts -> {B}"], FitnessRules.ModuleToModule([Node(A + ".Contracts", B), Node(B)]));
        Assert.Empty(FitnessRules.ModuleToModule([Node(A, B + ".Contracts"), Node(B + ".Contracts"), Node(B), Node("Estr.Api", A, B)]));
    }

    [Fact]
    public void FF03_flags_a_module_contracts_or_integration_that_references_a_host_or_a_client()
    {
        var graph = new[]
        {
            Node(A, "Estr.Api"), Node(A + ".Contracts", "Estr.ApiClient"), Node("Estr.Integrations.Zatca", "Estr.Hub"),
            Node("Estr.Api"), Node("Estr.ApiClient"), Node("Estr.Hub"),
        };
        Assert.Equal([$"{A} -> Estr.Api", $"{A}.Contracts -> Estr.ApiClient", "Estr.Integrations.Zatca -> Estr.Hub"], FitnessRules.ModulesToHostsOrClients(graph));
        Assert.Empty(FitnessRules.ModulesToHostsOrClients(SoundGraph()));
    }

    [Fact]
    public void FF03_flags_a_module_to_module_reference_from_an_integration() =>
        Assert.Equal(["Estr.Integrations.Zatca -> " + A], FitnessRules.ModuleToModule([Node("Estr.Integrations.Zatca", A), Node(A)]));

    [Fact]
    public void FF03_contracts_abstractions_may_reference_the_kernel_only()
    {
        Assert.Equal(["Estr.Contracts.Abstractions -> Estr.Application"], FitnessRules.AbstractionsReferences([Node("Estr.Contracts.Abstractions", "Estr.Kernel", "Estr.Application")]));
        Assert.Empty(FitnessRules.AbstractionsReferences(SoundGraph()));
    }

    [Fact]
    public void FF03_flags_a_building_block_that_reaches_a_module_a_host_or_a_client()
    {
        var graph = new[]
        {
            Node("Estr.Persistence", A, "Estr.Api", "Estr.ApiClient", "Estr.Kernel"),
            Node("Estr.Kernel"), Node(A), Node("Estr.Api"), Node("Estr.ApiClient"),
        };
        Assert.Equal(["Estr.Persistence -> " + A, "Estr.Persistence -> Estr.Api", "Estr.Persistence -> Estr.ApiClient"], FitnessRules.BuildingBlocksOutward(graph));
    }

    [Fact]
    public void FF03_flags_a_kernel_that_depends_on_something()
    {
        Assert.Equal(["Estr.Kernel -> Estr.Application"], FitnessRules.KernelReferences([Node("Estr.Kernel", "Estr.Application"), Node("Estr.Application")]));
        Assert.Empty(FitnessRules.KernelReferences(SoundGraph()));
    }

    [Fact]
    public void FF03_flags_contracts_that_reference_anything_but_the_kernel()
    {
        var graph = new[]
        {
            Node(A + ".Contracts", "Estr.Kernel", "Estr.Contracts.Abstractions", "Estr.Application", B + ".Contracts", A),
            Node(B + ".Contracts", "Estr.Kernel"),
        };
        Assert.Equal([$"{A}.Contracts -> Estr.Application", $"{A}.Contracts -> {B}.Contracts", $"{A}.Contracts -> {A}"], FitnessRules.ContractsReferences(graph));
        Assert.Empty(FitnessRules.ContractsReferences(SoundGraph()));
    }

    [Fact]
    public void FF03_flags_an_assembly_that_is_not_classified_so_nothing_escapes_the_checks()
    {
        var violations = FitnessRules.Unclassified([Node("Estr.Rogue", A), Node("Estr.Platform.A.Contracts"), Node("Estr.Api"), Node("Estr.Web"), Node("Estr.ApiClient")]);
        Assert.Equal(["Estr.Rogue"], violations.Select(v => v[..v.IndexOf(':', StringComparison.Ordinal)]));
        Assert.Empty(FitnessRules.Unclassified(SoundGraph()));
    }

    [Theory]
    [InlineData("Estr.Kernel", AssemblyKind.BuildingBlock)]
    [InlineData("Estr.Application", AssemblyKind.BuildingBlock)]
    [InlineData("Estr.Persistence", AssemblyKind.BuildingBlock)]
    [InlineData("Estr.Web", AssemblyKind.BuildingBlock)]
    [InlineData("Estr.Api", AssemblyKind.Host)]
    [InlineData("Estr.Migrator", AssemblyKind.Host)]
    [InlineData("Estr.ApiClient", AssemblyKind.Client)]
    [InlineData("Estr.Desktop", AssemblyKind.Client)]
    [InlineData("Estr.Platform.Access", AssemblyKind.Module)]
    [InlineData("Estr.Platform.Access.Contracts", AssemblyKind.Contracts)]
    [InlineData("Estr.Modules.Finance.GeneralLedger", AssemblyKind.Module)]
    [InlineData("Estr.Modules.Finance.GeneralLedger.Contracts", AssemblyKind.Contracts)]
    [InlineData("Estr.Billing", AssemblyKind.Unclassified)]
    [InlineData("Estr.Applicationx", AssemblyKind.Unclassified)]
    [InlineData("Estr.PlatformX.Foo", AssemblyKind.Unclassified)]
    public void FF03_classification(string name, AssemblyKind expected) =>
        Assert.Equal(expected, FitnessRules.Classify(name));

    [Fact]
    public void FF03_a_sound_graph_breaks_no_assembly_rule()
    {
        var graph = SoundGraph();
        Assert.Empty(FitnessRules.ModuleToModule(graph));
        Assert.Empty(FitnessRules.BuildingBlocksOutward(graph));
        Assert.Empty(FitnessRules.KernelReferences(graph));
        Assert.Empty(FitnessRules.ContractsReferences(graph));
        Assert.Empty(FitnessRules.Unclassified(graph));
        Assert.Empty(FitnessRules.Cycles(graph));
    }

    // ---- FF-03: namespaces inside a module assembly (real compiled assemblies, checked by the same functions as the real modules) ----

    [Fact]
    public void FF03_domain_may_not_reference_the_shared_application_block()
    {
        using var bad = Compile("namespace Estr.Fake.Domain { public sealed class Leaky { public Estr.Application.NotFoundException? Cause; } }");
        Assert.Equal(["Estr.Fake.Domain.Leaky"], FitnessRules.DomainViolations(bad.Types, "Estr.Fake"));
    }

    [Fact]
    public void FF03_domain_may_not_reference_the_unit_of_work_abstraction()
    {
        using var bad = Compile("namespace Estr.Fake.Domain { public sealed class Leaky { public Estr.Contracts.Abstractions.IUnitOfWork? Unit; } }");
        Assert.Equal(["Estr.Fake.Domain.Leaky"], FitnessRules.DomainViolations(bad.Types, "Estr.Fake"));
    }

    [Fact]
    public void FF03_domain_may_not_reference_its_own_application_infrastructure_api_or_contracts_layers()
    {
        using var bad = Compile("""
            namespace Estr.Fake.Application { public sealed class UseCase { } }
            namespace Estr.Fake.Infrastructure { public sealed class Repo { } }
            namespace Estr.Fake.Api { public sealed class Endpoint { } }
            namespace Estr.Fake.Contracts { public sealed class Face { } }
            namespace Estr.Fake.Domain
            {
                public sealed class One { public Estr.Fake.Application.UseCase? U; }
                public sealed class Two { public Estr.Fake.Infrastructure.Repo? R; }
                public sealed class Three { public Estr.Fake.Api.Endpoint? E; }
                public sealed class Four { public Estr.Fake.Contracts.Face? F; }
            }
            """);
        Assert.Equal(["Estr.Fake.Domain.Four", "Estr.Fake.Domain.One", "Estr.Fake.Domain.Three", "Estr.Fake.Domain.Two"],
            FitnessRules.DomainViolations(bad.Types, "Estr.Fake").Order(StringComparer.Ordinal));
    }

    [Fact]
    public void FF03_domain_may_use_the_kernel_the_bcl_and_itself_only()
    {
        using var good = Compile("""
            using System.Collections.Generic;
            namespace Estr.Fake.Domain
            {
                public sealed class Total { public Estr.Kernel.Money? Amount; public List<decimal> Parts = new(); public Total? Next; }
            }
            """);
        Assert.Empty(FitnessRules.DomainViolations(good.Types, "Estr.Fake"));
    }

    /// <summary>One synthetic Domain type per forbidden BCL family. Each must fail the rule although the allow-list admits every System.* by prefix.</summary>
    [Theory]
    [InlineData("System.Net.Http", "public System.Net.Http.HttpClient? Client;")]
    [InlineData("System.Net", "public static object M() => System.Net.Dns.GetHostName();")]
    [InlineData("System.Net.Sockets", "public System.Net.Sockets.Socket? S;")]
    [InlineData("System.Data", "public System.Data.Common.DbConnection? C;")]
    [InlineData("System.IO.FileStream", "public System.IO.FileStream? F;")]
    [InlineData("System.IO.FileInfo", "public static long M() => new System.IO.FileInfo(\"x\").Length;")]
    [InlineData("System.IO.Directory", "public static string[] M() => System.IO.Directory.GetFiles(\"x\");")]
    [InlineData("System.IO.Pipes", "public System.IO.Pipes.NamedPipeServerStream? P;")]
    [InlineData("System.IO.StreamReader", "public static string M(System.IO.Stream s) { using var r = new System.IO.StreamReader(s); return r.ReadToEnd(); }")]
    [InlineData("System.IO.Stream", "public System.IO.Stream? S;")]
    [InlineData("System.IO.StringReader", "public static string? M(string text) => new System.IO.StringReader(text).ReadLine();")]
    [InlineData("System.IO.MemoryStream", "public static int M() => new System.IO.MemoryStream().Capacity;")]
    [InlineData("embedded resource read", "public static System.IO.Stream? M() => typeof(Leaky).Assembly.GetManifestResourceStream(\"x.txt\");")]
    [InlineData("System.IO (static call)", "public static string M() => System.IO.File.ReadAllText(\"x\");")]
    [InlineData("System.Diagnostics.Process", "public System.Diagnostics.Process? P;")]
    [InlineData("System.Threading.Thread", "public System.Threading.Thread? T;")]
    [InlineData("System.Threading.ThreadPool", "public static bool M(System.Threading.WaitCallback cb) => System.Threading.ThreadPool.QueueUserWorkItem(cb);")]
    [InlineData("System.Reflection.Emit", "public System.Reflection.Emit.ILGenerator? G;")]
    [InlineData("System.Runtime.InteropServices.Marshal", "public static int M() => System.Runtime.InteropServices.Marshal.GetLastWin32Error();")]
    [InlineData("System.Runtime.InteropServices.NativeMemory", "public static unsafe void* M() => System.Runtime.InteropServices.NativeMemory.Alloc(8);")]
    [InlineData("a lambda that uses HttpClient (closure class)", "public static System.Func<object> M() => () => new System.Net.Http.HttpClient();")]
    [InlineData("Microsoft.Extensions", "public Microsoft.Extensions.Configuration.IConfiguration? C;")]
    [InlineData("Microsoft.Extensions (logging)", "public Microsoft.Extensions.Logging.ILogger? L;")]
    [InlineData("System.Environment (member use)", "public static string? M() => System.Environment.GetEnvironmentVariable(\"X\");")]
    [InlineData("System.Environment (property)", "public static string M() => System.Environment.MachineName;")]
    [InlineData("System.Security.Cryptography.X509Certificates", "public System.Security.Cryptography.X509Certificates.X509Certificate2? C;")]
    public void FF03_domain_may_not_use_a_forbidden_bcl_family(string family, string member)
    {
        using var bad = Compile("namespace Estr.Fake.Domain { public sealed class Leaky { " + member + " } }");
        Assert.True(FitnessRules.DomainViolations(bad.Types, "Estr.Fake").Contains("Estr.Fake.Domain.Leaky"), $"a Domain type using {family} must fail the rule");
    }

    [Fact]
    public void FF03_domain_may_not_use_the_legacy_configuration_namespace()
    {
        // System.Configuration lives in a package this solution does not reference, so the snippet declares a stand-in in that namespace.
        using var bad = Compile("namespace System.Configuration { public static class ConfigurationManager { public static string? Get(string key) => key; } } namespace Estr.Fake.Domain { public sealed class Leaky { public static string? M() => System.Configuration.ConfigurationManager.Get(\"x\"); } }");
        Assert.Contains("Estr.Fake.Domain.Leaky", FitnessRules.DomainViolations(bad.Types, "Estr.Fake"));
    }

    [Fact]
    public void FF03_a_domain_of_pure_rules_and_values_passes_the_allow_list_and_the_block_list()
    {
        using var good = Compile("""
            using System;
            using System.Collections.Generic;
            using System.Globalization;
            using System.Linq;
            using System.Text;
            namespace Estr.Fake.Domain
            {
                public sealed record Line(string Code, decimal Amount);

                public sealed class Rules
                {
                    public Estr.Kernel.Money? Total;
                    public static decimal Sum(IEnumerable<Line> lines) => Math.Round(lines.Sum(l => l.Amount), 2, MidpointRounding.AwayFromZero);

                    public static string Label(Line l, DateTimeOffset at, TimeSpan grace, Guid id) =>
                        new StringBuilder().Append(l.Code).Append(at.ToString("O", CultureInfo.InvariantCulture)).Append(grace).Append(id).ToString();
                }
            }
            """);
        Assert.Empty(FitnessRules.DomainViolations(good.Types, "Estr.Fake"));
    }

    [Fact]
    public void FF03_a_pinvoke_in_a_domain_type_is_found_though_it_names_no_type()
    {
        using var bad = Compile("""
            namespace Estr.Fake.Domain
            {
                public static class Native
                {
                    [System.Runtime.InteropServices.DllImport("kernel32")]
                    private static extern int GetTickCount();

                    public static int Ticks() => GetTickCount();
                }

                public static class Pure { public static int One() => 1; }
            }
            """);
        Assert.Equal(["Estr.Fake.Domain.Native.GetTickCount"], FitnessRules.PInvokeViolations(bad.Module, AssemblyKind.Module, "Estr.Fake"));
        // The dependency rules alone do not see it: this is why the P/Invoke check exists.
        Assert.DoesNotContain("Estr.Fake.Domain.Native", FitnessRules.DomainViolations(bad.Types, "Estr.Fake"));
    }

    [Fact]
    public void FF03_a_pinvoke_is_found_in_contracts_kernel_and_abstractions_assemblies_whole()
    {
        using var bad = Compile("""
            namespace Estr.Fake
            {
                public static class Anywhere
                {
                    [System.Runtime.InteropServices.DllImport("user32")]
                    public static extern int GetDoubleClickTime();
                }
            }
            """);
        Assert.Equal(["Estr.Fake.Anywhere.GetDoubleClickTime"], FitnessRules.PInvokeViolations(bad.Module, AssemblyKind.Contracts, "Estr.Fake.Contracts"));
        Assert.Equal(["Estr.Fake.Anywhere.GetDoubleClickTime"], FitnessRules.PInvokeViolations(bad.Module, AssemblyKind.BuildingBlock, "Estr.Kernel"));
        Assert.Equal(["Estr.Fake.Anywhere.GetDoubleClickTime"], FitnessRules.PInvokeViolations(bad.Module, AssemblyKind.BuildingBlock, "Estr.Contracts.Abstractions"));
        // Not a pure assembly (a host or an Application block may call native code through its own layer): out of this rule.
        Assert.Empty(FitnessRules.PInvokeViolations(bad.Module, AssemblyKind.Host, "Estr.Api"));
    }

    [Fact]
    public void FF03_a_module_pinvoke_outside_its_domain_is_not_this_rules_business_and_a_sound_domain_is_clean()
    {
        using var module = Compile("""
            namespace Estr.Fake.Infrastructure
            {
                public static class Native { [System.Runtime.InteropServices.DllImport("kernel32")] public static extern int GetTickCount(); }
            }
            namespace Estr.Fake.Domain { public static class Pure { public static int One() => 1; } }
            """);
        Assert.Empty(FitnessRules.PInvokeViolations(module.Module, AssemblyKind.Module, "Estr.Fake"));
    }

    /// <summary>
    /// Canary for the in-memory approach: NetArchTest only offers file and assembly entry points publicly (the file one keeps the file locked on Windows),
    /// so <see cref="Synthetic"/> calls an internal constructor by reflection. If a NetArchTest update changes it, this fails with the instruction to fix it.
    /// </summary>
    [Fact]
    public void FF03_canary_netarchtest_internal_constructor_still_works()
    {
        const string instruction = "NetArchTest internal ctor changed; update FitnessRulesSelfTests.Synthetic";
        IReadOnlyList<string> violations;
        try
        {
            using var trivial = Compile("namespace Estr.Fake.Domain { public sealed class T { public Estr.Application.NotFoundException? N; } }");
            violations = FitnessRules.DomainViolations(trivial.Types, "Estr.Fake");
        }
        catch (Exception ex) when (ex is MissingMethodException or System.Reflection.TargetInvocationException or InvalidCastException or ArgumentException or NullReferenceException)
        {
            Assert.Fail(instruction + ": " + ex.Message);
            return;
        }

        // A reader that loads no types would pass every rule silently; the one violating type must come back.
        Assert.True(violations.SequenceEqual(["Estr.Fake.Domain.T"], StringComparer.Ordinal), instruction + ": the synthetic module was read as empty");
    }

    [Fact]
    public void FF03_application_may_not_reach_infrastructure_and_infrastructure_may_not_reach_api()
    {
        using var bad = Compile("""
            namespace Estr.Fake.Infrastructure { public sealed class Repo { public Estr.Fake.Api.Endpoint? E; } }
            namespace Estr.Fake.Api { public sealed class Endpoint { } }
            namespace Estr.Fake.Application { public sealed class UseCase { public Estr.Fake.Infrastructure.Repo? R; } }
            """);
        Assert.Equal(["Estr.Fake.Application.UseCase"], FitnessRules.ApplicationViolations(bad.Types, "Estr.Fake"));
        Assert.Equal(["Estr.Fake.Infrastructure.Repo"], FitnessRules.InfrastructureViolations(bad.Types, "Estr.Fake"));
    }

    [Fact]
    public void FF03_a_sound_module_assembly_breaks_no_layer_rule()
    {
        using var good = Compile("""
            namespace Estr.Fake.Domain { public sealed class Total { public decimal Value; } }
            namespace Estr.Fake.Application { public sealed class UseCase { public Estr.Fake.Domain.Total? T; public Estr.Application.NotFoundException? N; } }
            namespace Estr.Fake.Infrastructure { public sealed class Repo { public Estr.Fake.Application.UseCase? U; } }
            namespace Estr.Fake.Api { public sealed class Endpoint { public Estr.Fake.Infrastructure.Repo? R; } }
            """);
        Assert.Empty(FitnessRules.DomainViolations(good.Types, "Estr.Fake"));
        Assert.Empty(FitnessRules.ApplicationViolations(good.Types, "Estr.Fake"));
        Assert.Empty(FitnessRules.InfrastructureViolations(good.Types, "Estr.Fake"));
    }

    [Fact]
    public void FF03_kernel_may_not_declare_a_task_returning_interface()
    {
        using var bad = Compile("""
            using System.Threading.Tasks;
            namespace Estr.Fake.Kernel
            {
                public interface IAsyncPort { Task<int> RunAsync(); }
                public interface IValuePort { ValueTask Run(); }
                public interface ISyncPort { int Run(); }
                public sealed class Value { public int N; }
            }
            """);
        Assert.Equal(["Estr.Fake.Kernel.IAsyncPort", "Estr.Fake.Kernel.IValuePort"], FitnessRules.KernelPurityViolations(bad.Types).Order(StringComparer.Ordinal));
        using var good = Compile("namespace Estr.Fake.Kernel { public interface ISyncPort { int Run(); } public sealed class Value { public int N; } }");
        Assert.Empty(FitnessRules.KernelPurityViolations(good.Types));
    }

    [Fact]
    public void FF03_the_kernel_rule_is_not_vacuous_it_fires_on_the_real_abstractions_assembly()
    {
        var abstractions = Types.InAssembly(typeof(Estr.Contracts.Abstractions.IUnitOfWork).Assembly);
        Assert.Contains("Estr.Contracts.Abstractions.IUnitOfWork", FitnessRules.KernelPurityViolations(abstractions));
    }

    [Fact]
    public void FF03_host_to_host_rule_fires_when_the_worker_references_the_api()
    {
        var graph = new List<AssemblyNode>
        {
            new("Estr.Worker", ["Estr.Api", "Estr.Persistence"]),
            new("Estr.Api", ["Estr.Persistence"]),
            new("Estr.Persistence", []),
        };
        Assert.Equal(["Estr.Worker -> Estr.Api"], FitnessRules.HostToHost(graph));
        Assert.Empty(FitnessRules.HostToHost(SoundGraph()));
    }

    // ---- the registry (one line classifies a new assembly) ----

    [Theory]
    [InlineData("Estr.Messaging", AssemblyKind.BuildingBlock)]
    [InlineData("Estr.Contracts.Abstractions", AssemblyKind.BuildingBlock)]
    [InlineData("Estr.AiWorker", AssemblyKind.Host)]
    [InlineData("Estr.Hub", AssemblyKind.Host)]
    [InlineData("Estr.Worker", AssemblyKind.Host)]
    [InlineData("Estr.Integrations.Zatca", AssemblyKind.Integration)]
    [InlineData("Estr.Integrations.Zatca.Contracts", AssemblyKind.Contracts)]
    public void FF03_registry_lists_the_planned_assemblies(string name, AssemblyKind expected) =>
        Assert.Equal(expected, FitnessRules.Classify(name));

    [Theory]
    [InlineData("Estr.Rogue")]
    [InlineData("Estr.Integrations")]
    [InlineData("Estr.Messaging.Extra")]
    [InlineData("Estr.Platform.")]
    [InlineData("Estr.HubX")]
    public void FF03_an_assembly_not_in_the_registry_is_unclassified_and_fails(string name)
    {
        Assert.Equal(AssemblyKind.Unclassified, FitnessRules.Classify(name));
        Assert.Single(FitnessRules.Unclassified([Node(name)]));
    }

    [Fact]
    public void FF03_registry_has_no_duplicate_pattern() =>
        Assert.Equal(AssemblyRegistry.Lines.Count, AssemblyRegistry.Lines.Select(l => l.Pattern).Distinct(StringComparer.Ordinal).Count());

    /// <summary>A compiled snippet held in memory only: no temporary file is ever written, so nothing is left behind to delete.</summary>
    private sealed class Synthetic(Mono.Cecil.ModuleDefinition module, MemoryStream image) : IDisposable
    {
        public Mono.Cecil.ModuleDefinition Module => module;

        /// <summary>NetArchTest only offers file and assembly entry points; its constructor over type definitions is internal, so it is called by reflection to stay file-free.</summary>
        public Types Types { get; } = (Types)Activator.CreateInstance(typeof(Types), System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public, null, [module.GetTypes().ToList()], null)!;

        public void Dispose()
        {
            module.Dispose();
            image.Dispose();
        }
    }

    /// <summary>The framework and Microsoft.Extensions assemblies a synthetic Domain type may be written against (read once).</summary>
    private static readonly Lazy<IReadOnlyList<MetadataReference>> FrameworkReferences = new(() =>
        ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? string.Empty).Split(Path.PathSeparator)
            .Where(p => Path.GetFileName(p) is { } f && (f.StartsWith("System.", StringComparison.Ordinal) || f.StartsWith("Microsoft.Extensions.", StringComparison.Ordinal) || f is "netstandard.dll" or "mscorlib.dll"))
            .Select(p => (MetadataReference)MetadataReference.CreateFromFile(p))
            .ToList());

    /// <summary>Compiles a snippet against the real Estr.Application, Estr.Contracts.Abstractions and Estr.Kernel.</summary>
    private static Synthetic Compile(string code)
    {
        var references = FrameworkReferences.Value
            .Append(MetadataReference.CreateFromFile(typeof(Estr.Application.NotFoundException).Assembly.Location))
            .Append(MetadataReference.CreateFromFile(typeof(Estr.Contracts.Abstractions.IUnitOfWork).Assembly.Location))
            .Append(MetadataReference.CreateFromFile(typeof(Estr.Kernel.Money).Assembly.Location));
        var name = "Estr.Synthetic." + Guid.NewGuid().ToString("N");
        var compilation = CSharpCompilation.Create(name, [CSharpSyntaxTree.ParseText(code)], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable, allowUnsafe: true));
        var image = new MemoryStream();
        var emit = compilation.Emit(image);
        Assert.True(emit.Success, string.Join("; ", emit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
        image.Position = 0;
        return new Synthetic(Mono.Cecil.ModuleDefinition.ReadModule(image, new Mono.Cecil.ReaderParameters(Mono.Cecil.ReadingMode.Immediate)), image);
    }
}
