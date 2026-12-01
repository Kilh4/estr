using System.Reflection;
using NetArchTest.Rules;

namespace Estr.ArchitectureTests;

/// <summary>FF-03: layers depend inward, and a module reaches another module only through its Contracts (constitution 10). The rules live in <see cref="FitnessRules"/>; FitnessRulesSelfTests proves they fire.</summary>
public sealed class ModuleBoundaryTests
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
    public void FF03_domain_depends_on_nothing_outward(string module) =>
        Assert.Empty(FitnessRules.DomainViolations(Types.InAssembly(Load(module)), module));

    [Theory]
    [MemberData(nameof(Modules))]
    public void FF03_application_does_not_depend_on_infrastructure_or_api(string module) =>
        Assert.Empty(FitnessRules.ApplicationViolations(Types.InAssembly(Load(module)), module));

    [Theory]
    [MemberData(nameof(Modules))]
    public void FF03_infrastructure_does_not_depend_on_api(string module) =>
        Assert.Empty(FitnessRules.InfrastructureViolations(Types.InAssembly(Load(module)), module));

    [Fact]
    public void FF03_a_module_references_other_modules_only_through_their_contracts() =>
        Assert.Empty(FitnessRules.ModuleToModule(EstrAssemblies.Nodes));

    [Fact]
    public void FF03_modules_do_not_reference_hosts_or_clients() =>
        Assert.Empty(FitnessRules.ModulesToHostsOrClients(EstrAssemblies.Nodes));

    [Fact]
    public void FF03_hosts_do_not_reference_other_hosts() =>
        Assert.Empty(FitnessRules.HostToHost(EstrAssemblies.Nodes));

    [Fact]
    public void FF03_the_worker_host_is_built_and_is_a_host()
    {
        var worker = Assert.Single(EstrAssemblies.Nodes, n => n.Name == "Estr.Worker");
        Assert.Equal(AssemblyKind.Host, worker.Kind);
        Assert.DoesNotContain("Estr.Api", worker.References);
        Assert.DoesNotContain("Estr.ApiClient", worker.References);
    }

    [Fact]
    public void FF03_building_blocks_do_not_depend_on_modules_hosts_or_clients() =>
        Assert.Empty(FitnessRules.BuildingBlocksOutward(EstrAssemblies.Nodes));

    [Fact]
    public void FF03_kernel_depends_on_nothing() =>
        Assert.Empty(FitnessRules.KernelReferences(EstrAssemblies.Nodes));

    [Fact]
    public void FF03_kernel_has_no_task_returning_interface() =>
        Assert.Empty(FitnessRules.KernelPurityViolations(Types.InAssembly(Load("Estr.Kernel"))));

    [Fact]
    public void FF03_contracts_abstractions_depends_on_the_kernel_only()
    {
        Assert.Contains(EstrAssemblies.Nodes, n => n.Name == "Estr.Contracts.Abstractions");
        Assert.Empty(FitnessRules.AbstractionsReferences(EstrAssemblies.Nodes));
    }

    [Fact]
    public void FF03_every_estr_assembly_is_classified() =>
        Assert.Empty(FitnessRules.Unclassified(EstrAssemblies.Nodes));

    [Fact]
    public void FF03_contracts_reference_only_the_kernel_and_the_contracts_abstractions()
    {
        var nodes = EstrAssemblies.Nodes;
        Assert.True(nodes.Count(n => n.Kind == AssemblyKind.Contracts) >= 7, "expected every Contracts assembly to be loaded");
        Assert.Empty(FitnessRules.ContractsReferences(nodes));
    }

    [Fact]
    public void FF03_no_native_entry_point_in_any_domain_contracts_abstractions_or_kernel()
    {
        var violations = new List<string>();
        foreach (var assembly in EstrAssemblies.All)
        {
            var name = EstrAssemblies.Name(assembly);
            using var module = Mono.Cecil.ModuleDefinition.ReadModule(assembly.Location);
            violations.AddRange(FitnessRules.PInvokeViolations(module, FitnessRules.Classify(name), name));
        }

        Assert.Empty(violations);
        Assert.Contains(EstrAssemblies.All, a => EstrAssemblies.Name(a) == "Estr.Kernel");
    }

    private static Assembly Load(string name) => EstrAssemblies.All.Single(a => EstrAssemblies.Name(a) == name);
}
