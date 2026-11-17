using System.Globalization;
using System.Runtime.CompilerServices;

namespace Estr.ArchitectureTests;

/// <summary>FF-01 (no cycles between components) and FF-04 (distance from the main sequence per module).</summary>
public sealed class ComponentMetricsTests(ITestOutputHelper output)
{
    private const double WarnAbove = 0.2;
    private const double FailAbove = 0.4;

    [Fact]
    public void FF01_no_dependency_cycles_between_estr_assemblies()
    {
        var graph = EstrAssemblies.All.ToDictionary(EstrAssemblies.Name, EstrAssemblies.EstrReferences, StringComparer.Ordinal);
        var cycles = new List<string>();
        var state = new Dictionary<string, int>(StringComparer.Ordinal);
        var stack = new Stack<string>();

        void Visit(string node)
        {
            state[node] = 1;
            stack.Push(node);
            foreach (var next in graph.GetValueOrDefault(node, []))
            {
                if (!graph.ContainsKey(next))
                {
                    continue;
                }

                if (state.GetValueOrDefault(next) == 1)
                {
                    cycles.Add(string.Join(" -> ", stack.Reverse().SkipWhile(n => n != next).Append(next)));
                }
                else if (state.GetValueOrDefault(next) == 0)
                {
                    Visit(next);
                }
            }

            stack.Pop();
            state[node] = 2;
        }

        foreach (var node in graph.Keys)
        {
            if (state.GetValueOrDefault(node) == 0)
            {
                Visit(node);
            }
        }

        Assert.True(graph.Count >= 6, $"expected the production assemblies to be loaded, found {graph.Count}");
        Assert.Empty(cycles);
    }

    [Fact]
    public void FF04_distance_from_main_sequence_per_module()
    {
        var all = EstrAssemblies.All;
        var failures = new List<string>();
        foreach (var module in EstrAssemblies.Modules)
        {
            var name = EstrAssemblies.Name(module);
            var ce = EstrAssemblies.EstrReferences(module).Count;
            var ca = all.Count(a => EstrAssemblies.EstrReferences(a).Contains(name, StringComparer.Ordinal));
            var instability = ce + ca == 0 ? 0 : (double)ce / (ce + ca);
            var types = module.GetTypes().Where(t => !t.IsDefined(typeof(CompilerGeneratedAttribute), false) && !t.Name.StartsWith('<')).ToList();
            var abstractTypes = types.Count(t => t.IsInterface || (t.IsAbstract && !t.IsSealed));
            var abstractness = types.Count == 0 ? 0 : (double)abstractTypes / types.Count;
            var distance = Math.Abs(abstractness + instability - 1);
            var line = string.Create(CultureInfo.InvariantCulture, $"{name}: Ce={ce} Ca={ca} I={instability:F2} A={abstractness:F2} D={distance:F2}");
            output.WriteLine(distance > WarnAbove ? line + "  WARNING: D above 0.2" : line);
            if (distance > FailAbove)
            {
                failures.Add(line);
            }
        }

        Assert.NotEmpty(EstrAssemblies.Modules);
        Assert.Empty(failures);
    }
}
