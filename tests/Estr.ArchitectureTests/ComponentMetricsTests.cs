namespace Estr.ArchitectureTests;

/// <summary>FF-01 (no cycles between components) and FF-04 (distance from the main sequence per module). The rules live in <see cref="FitnessRules"/>; FitnessRulesSelfTests proves they fire.</summary>
public sealed class ComponentMetricsTests(ITestOutputHelper output)
{
    [Fact]
    public void FF01_no_dependency_cycles_between_estr_assemblies()
    {
        var nodes = EstrAssemblies.Nodes;
        Assert.True(nodes.Count >= 6, $"expected the production assemblies to be loaded, found {nodes.Count}");
        Assert.Empty(FitnessRules.Cycles(nodes));
    }

    [Fact]
    public void FF04_distance_from_main_sequence_per_module()
    {
        var metrics = FitnessRules.Metrics(EstrAssemblies.Nodes);
        foreach (var m in metrics)
        {
            output.WriteLine(m.Distance > FitnessRules.DistanceWarnAbove ? m.Describe() + "  WARNING: D above 0.2" : m.Describe());
        }

        Assert.NotEmpty(metrics);
        Assert.Empty(FitnessRules.DistanceFailures(metrics).Select(m => m.Describe()));
    }
}
