namespace Estr.ArchitectureTests;

/// <summary>Pure rule functions, so each can be checked against a synthetic graph that must fail (self-tests).</summary>
public static class Rules
{
    /// <summary>FF-01: module-to-module edges, then every cycle (Tarjan's strongly connected components of size &gt; 1 or self-loop).</summary>
    public static IReadOnlyList<IReadOnlyList<string>> ModuleCycles(IEnumerable<ProjectNode> projects)
    {
        var graph = ModuleGraph(projects);
        var index = 0;
        var stack = new Stack<string>();
        var onStack = new HashSet<string>(StringComparer.Ordinal);
        var indices = new Dictionary<string, int>(StringComparer.Ordinal);
        var low = new Dictionary<string, int>(StringComparer.Ordinal);
        var result = new List<IReadOnlyList<string>>();

        void Visit(string v)
        {
            indices[v] = low[v] = index++;
            stack.Push(v);
            onStack.Add(v);
            foreach (var w in graph[v])
            {
                if (!indices.TryGetValue(w, out var wIndex))
                {
                    Visit(w);
                    low[v] = Math.Min(low[v], low[w]);
                }
                else if (onStack.Contains(w))
                {
                    low[v] = Math.Min(low[v], wIndex);
                }
            }

            if (low[v] == indices[v])
            {
                var component = new List<string>();
                string w;
                do
                {
                    w = stack.Pop();
                    onStack.Remove(w);
                    component.Add(w);
                }
                while (!string.Equals(w, v, StringComparison.Ordinal));

                if (component.Count > 1 || graph[v].Contains(v))
                {
                    component.Sort(StringComparer.Ordinal);
                    result.Add(component);
                }
            }
        }

        foreach (var v in graph.Keys.OrderBy(k => k, StringComparer.Ordinal))
        {
            if (!indices.ContainsKey(v))
            {
                Visit(v);
            }
        }

        return result;
    }

    private static bool IsModuleLayer(Layer l) => l is Layer.Domain or Layer.Contracts or Layer.Application or Layer.Infrastructure or Layer.Api;

    /// <summary>Edges between different business modules (building blocks, hosts, clients excluded).</summary>
    public static Dictionary<string, HashSet<string>> ModuleGraph(IEnumerable<ProjectNode> projects)
    {
        var list = projects.Where(p => p.Layer == Layer.BuildingBlock || IsModuleLayer(p.Layer) || p.Layer == Layer.Unclassified).ToList();
        var byName = list.ToDictionary(p => p.Name, StringComparer.Ordinal);
        var graph = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var p in list.Where(p => p.Layer != Layer.BuildingBlock))
        {
            graph.TryAdd(p.Module, new HashSet<string>(StringComparer.Ordinal));
        }

        foreach (var p in list.Where(p => p.Layer != Layer.BuildingBlock))
        {
            foreach (var r in p.References)
            {
                if (byName.TryGetValue(r, out var target) && target.Layer != Layer.BuildingBlock
                    && !string.Equals(target.Module, p.Module, StringComparison.Ordinal))
                {
                    graph[p.Module].Add(target.Module);
                }
            }
        }

        return graph;
    }

    /// <summary>FF-03: layers depend inward, and another module is reached only through its Contracts.</summary>
    public static IReadOnlyList<string> LayerViolations(IEnumerable<ProjectNode> projects)
    {
        var list = projects.ToList();
        var byName = list.ToDictionary(p => p.Name, StringComparer.Ordinal);
        var violations = new List<string>();
        foreach (var p in list)
        {
            if (p.Layer == Layer.Unclassified)
            {
                violations.Add($"{p.Name}: unclassified project — name it Estr.<Module>.<Domain|Contracts|Application|Infrastructure|Api> or place it under src/Hosts, src/Clients or src/Integrations");
            }

            foreach (var r in p.References)
            {
                if (!byName.TryGetValue(r, out var target))
                {
                    if (!r.EndsWith(".Tests", StringComparison.Ordinal) && !r.StartsWith("Estr.TestHarness", StringComparison.Ordinal))
                    {
                        violations.Add($"{p.Name} → {r}: reference to a project outside src");
                    }

                    continue;
                }

                var why = Forbidden(p, target);
                if (why is not null)
                {
                    violations.Add($"{p.Name} → {target.Name}: {why}");
                }
            }
        }

        return violations;
    }

    private static string? Forbidden(ProjectNode from, ProjectNode to)
    {
        if (to.Layer is Layer.Host or Layer.Client)
        {
            return "nothing may depend on a host or a client";
        }

        if (to.Layer == Layer.Unclassified)
        {
            return "reference to an unclassified project";
        }

        if (from.Layer is Layer.Host or Layer.Client or Layer.Integration)
        {
            // Composition roots and adapters may use modules; Integrations only through Contracts.
            return from.Layer == Layer.Integration && IsModuleLayer(to.Layer) && to.Layer != Layer.Contracts
                ? "an integration reaches a module only through its Contracts"
                : null;
        }

        if (to.Layer == Layer.Integration)
        {
            return from.Layer == Layer.Infrastructure ? null : "only Infrastructure may use an integration adapter";
        }

        if (from.Layer == Layer.BuildingBlock)
        {
            return to.Layer == Layer.BuildingBlock ? null : "a building block must not depend on a module";
        }

        var sameModule = string.Equals(from.Module, to.Module, StringComparison.Ordinal);
        if (to.Layer == Layer.BuildingBlock)
        {
            return from.Layer switch
            {
                Layer.Domain or Layer.Contracts when !string.Equals(to.Name, "Estr.Kernel", StringComparison.Ordinal)
                    => "Domain and Contracts may use Estr.Kernel only",
                _ => null,
            };
        }

        if (!sameModule)
        {
            return to.Layer == Layer.Contracts && from.Layer is Layer.Application or Layer.Infrastructure or Layer.Api
                ? null
                : "another module is reached only through its Contracts, from Application/Infrastructure/Api";
        }

        Layer[] allowed = from.Layer switch
        {
            Layer.Domain => [],
            Layer.Contracts => [],
            Layer.Application => [Layer.Domain, Layer.Contracts],
            Layer.Infrastructure => [Layer.Domain, Layer.Contracts, Layer.Application],
            Layer.Api => [Layer.Contracts, Layer.Application],
            _ => [],
        };
        return allowed.Contains(to.Layer) ? null : $"{from.Layer} must not depend on {to.Layer}";
    }

    /// <summary>FF-04 metrics for one module (Martin): I = Ce/(Ca+Ce), A = abstract/total, D = |A + I − 1|. I is undefined without coupling.</summary>
    public sealed record ModuleMetrics(string Module, int Ca, int Ce, double? Instability, double Abstractness, double? Distance);

    public static IReadOnlyList<ModuleMetrics> Metrics(IEnumerable<ProjectNode> projects, Func<string, (int Abstract, int Total)> typeCounts)
    {
        ArgumentNullException.ThrowIfNull(typeCounts);
        var list = projects.ToList();
        var graph = ModuleGraph(list);
        var result = new List<ModuleMetrics>();
        foreach (var module in graph.Keys.OrderBy(k => k, StringComparer.Ordinal))
        {
            var ce = graph[module].Count;
            var ca = graph.Count(kv => kv.Value.Contains(module));
            int abs = 0, total = 0;
            foreach (var p in list.Where(p => string.Equals(p.Module, module, StringComparison.Ordinal) && p.Layer != Layer.BuildingBlock))
            {
                var (a, t) = typeCounts(p.Name);
                abs += a;
                total += t;
            }

            var abstractness = total == 0 ? 0d : (double)abs / total;
            double? instability = ca + ce == 0 ? null : (double)ce / (ca + ce);
            double? distance = instability is null ? null : Math.Abs(abstractness + instability.Value - 1d);
            result.Add(new ModuleMetrics(module, ca, ce, instability, abstractness, distance));
        }

        return result;
    }
}
