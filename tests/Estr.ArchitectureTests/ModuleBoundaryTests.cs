using System.Reflection;
using NetArchTest.Rules;

namespace Estr.ArchitectureTests;

/// <summary>FF-03: layers depend inward, and a module reaches another module only through its Contracts (constitution 10).</summary>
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
    public void FF03_domain_depends_on_nothing_outward(string module)
    {
        var result = Types.InAssembly(Load(module)).That().ResideInNamespace($"{module}.Domain")
            .ShouldNot().HaveDependencyOnAny($"{module}.Application", $"{module}.Infrastructure", $"{module}.Api", "Estr.Persistence", "Estr.Web", "Npgsql", "Microsoft.AspNetCore", "System.Net.Http")
            .GetResult();
        Assert.True(result.IsSuccessful, Describe(result));
    }

    [Theory]
    [MemberData(nameof(Modules))]
    public void FF03_application_does_not_depend_on_infrastructure_or_api(string module)
    {
        var result = Types.InAssembly(Load(module)).That().ResideInNamespace($"{module}.Application")
            .ShouldNot().HaveDependencyOnAny($"{module}.Infrastructure", $"{module}.Api", "Estr.Persistence", "Estr.Web", "Npgsql", "Microsoft.AspNetCore")
            .GetResult();
        Assert.True(result.IsSuccessful, Describe(result));
    }

    [Theory]
    [MemberData(nameof(Modules))]
    public void FF03_infrastructure_does_not_depend_on_api(string module)
    {
        var result = Types.InAssembly(Load(module)).That().ResideInNamespace($"{module}.Infrastructure")
            .ShouldNot().HaveDependencyOn($"{module}.Api").GetResult();
        Assert.True(result.IsSuccessful, Describe(result));
    }

    [Fact]
    public void FF03_a_module_references_other_modules_only_through_their_contracts()
    {
        var modules = EstrAssemblies.Modules.Select(EstrAssemblies.Name).ToHashSet(StringComparer.Ordinal);
        var violations = new List<string>();
        foreach (var assembly in EstrAssemblies.All.Where(a => EstrAssemblies.IsModule(a) || EstrAssemblies.IsContracts(a)))
        {
            var self = EstrAssemblies.Name(assembly);
            violations.AddRange(EstrAssemblies.EstrReferences(assembly).Where(r => modules.Contains(r) && r != self).Select(r => $"{self} -> {r}"));
        }

        Assert.Empty(violations);
    }

    [Fact]
    public void FF03_building_blocks_do_not_depend_on_modules_or_hosts()
    {
        var blocks = new[] { "Estr.Kernel", "Estr.Application", "Estr.Persistence", "Estr.Web" };
        var violations = EstrAssemblies.All.Where(a => blocks.Contains(EstrAssemblies.Name(a)))
            .SelectMany(a => EstrAssemblies.EstrReferences(a)
                .Where(r => r.StartsWith("Estr.Platform.", StringComparison.Ordinal) || r.StartsWith("Estr.Modules.", StringComparison.Ordinal) || r is "Estr.Api" or "Estr.Migrator")
                .Select(r => $"{EstrAssemblies.Name(a)} -> {r}"))
            .ToList();
        Assert.Empty(violations);
    }

    [Fact]
    public void FF03_kernel_depends_on_nothing()
    {
        var kernel = EstrAssemblies.All.Single(a => EstrAssemblies.Name(a) == "Estr.Kernel");
        Assert.Empty(EstrAssemblies.EstrReferences(kernel));
    }

    private static Assembly Load(string name) => EstrAssemblies.All.Single(a => EstrAssemblies.Name(a) == name);

    private static string Describe(NetArchTest.Rules.TestResult result) =>
        result.IsSuccessful ? string.Empty : "violations: " + string.Join(", ", result.FailingTypeNames ?? []);
}
