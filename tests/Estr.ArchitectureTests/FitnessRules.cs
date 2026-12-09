using System.Globalization;
using NetArchTest.Rules;

namespace Estr.ArchitectureTests;

/// <summary>One production assembly as the fitness functions see it: its Estr.* references and its type counts. No reflection, so a test can build any graph by hand.</summary>
internal sealed record AssemblyNode(string Name, IReadOnlyList<string> References, int AbstractTypes = 0, int TotalTypes = 0)
{
    public AssemblyKind Kind => FitnessRules.Classify(Name);
}

/// <summary>FF-04 numbers for one module. <see cref="Instability"/> and <see cref="Distance"/> are null ("n/a") when the module is coupled to nothing.</summary>
internal sealed record ModuleMetric(string Name, int Ce, int Ca, decimal? Instability, decimal Abstractness, decimal? Distance)
{
    public string Describe() => string.Create(CultureInfo.InvariantCulture,
        $"{Name}: Ce={Ce} Ca={Ca} I={Format(Instability)} A={Abstractness:F2} D={Format(Distance)}");

    private static string Format(decimal? value) => value is null ? "n/a" : value.Value.ToString("F2", CultureInfo.InvariantCulture);
}

/// <summary>
/// FF-01, FF-03 and FF-04 as pure functions over an in-memory graph, so that the real tests (which feed them the loaded assemblies)
/// and the self-tests (which feed them deliberately broken graphs) run the very same code. Metrics are decimal: no floating point anywhere.
/// </summary>
internal static class FitnessRules
{
    public const decimal DistanceWarnAbove = 0.2m;
    public const decimal DistanceFailAbove = 0.4m;

    /// <summary>Delegates to <see cref="AssemblyRegistry"/>, the single table of what each assembly is.</summary>
    public static AssemblyKind Classify(string name) => AssemblyRegistry.Classify(name);

    private static Dictionary<string, IReadOnlyList<string>> Index(IEnumerable<AssemblyNode> nodes) =>
        nodes.ToDictionary(n => n.Name, n => n.References, StringComparer.Ordinal);

    // ---- FF-01 ----

    /// <summary>Every dependency cycle among the given assemblies, each as "A -> B -> A". References to assemblies outside the graph are ignored.</summary>
    public static IReadOnlyList<string> Cycles(IReadOnlyList<AssemblyNode> nodes)
    {
        var graph = Index(nodes);
        var cycles = new List<string>();
        var state = new Dictionary<string, int>(StringComparer.Ordinal);
        var path = new List<string>();
        foreach (var node in graph.Keys.OrderBy(k => k, StringComparer.Ordinal).Where(k => !state.ContainsKey(k)))
        {
            Visit(node, graph, state, path, cycles);
        }

        return cycles;
    }

    private static void Visit(string node, Dictionary<string, IReadOnlyList<string>> graph, Dictionary<string, int> state, List<string> path, List<string> cycles)
    {
        state[node] = 1;
        path.Add(node);
        foreach (var next in graph[node].Where(graph.ContainsKey))
        {
            var seen = state.GetValueOrDefault(next);
            if (seen == 1)
            {
                cycles.Add(string.Join(" -> ", path.SkipWhile(n => !string.Equals(n, next, StringComparison.Ordinal)).Append(next)));
            }
            else if (seen == 0)
            {
                Visit(next, graph, state, path, cycles);
            }
        }

        path.RemoveAt(path.Count - 1);
        state[node] = 2;
    }

    // ---- FF-03 (assembly graph) ----

    /// <summary>An assembly that the registry does not list (not a building block, host, client, integration, module or Contracts). Nothing may escape the other checks by having an unknown name.</summary>
    public static IReadOnlyList<string> Unclassified(IReadOnlyList<AssemblyNode> nodes) =>
        nodes.Where(n => n.Kind == AssemblyKind.Unclassified)
            .Select(n => $"{n.Name}: unclassified; add one line for it to AssemblyRegistry (building block, host, client, integration, module or Contracts), or name it Estr.Platform.* / Estr.Modules.*")
            .ToList();

    private static bool IsModuleLike(AssemblyNode n) => n.Kind is AssemblyKind.Module or AssemblyKind.Contracts or AssemblyKind.Integration;

    /// <summary>A module, Contracts or integration assembly that references another module's implementation (only its Contracts may be referenced).</summary>
    public static IReadOnlyList<string> ModuleToModule(IReadOnlyList<AssemblyNode> nodes) =>
        Edges(nodes, IsModuleLike, (from, to) => to.Kind == AssemblyKind.Module && from.Name != to.Name);

    /// <summary>A module, Contracts or integration assembly that references a host or a client: modules are composed by hosts, never the reverse.</summary>
    public static IReadOnlyList<string> ModulesToHostsOrClients(IReadOnlyList<AssemblyNode> nodes) =>
        Edges(nodes, IsModuleLike, (_, to) => to.Kind is AssemblyKind.Host or AssemblyKind.Client);

    /// <summary>A host that references another host: hosts compose modules and share nothing with each other (the Worker must not need the API, nor the API the Worker).</summary>
    public static IReadOnlyList<string> HostToHost(IReadOnlyList<AssemblyNode> nodes) =>
        Edges(nodes, n => n.Kind == AssemblyKind.Host, (from, to) => to.Kind == AssemblyKind.Host && from.Name != to.Name);

    /// <summary>A building block that references anything that is not a building block (a module, host or client).</summary>
    public static IReadOnlyList<string> BuildingBlocksOutward(IReadOnlyList<AssemblyNode> nodes) =>
        Edges(nodes, n => n.Kind == AssemblyKind.BuildingBlock, (_, to) => to.Kind != AssemblyKind.BuildingBlock);

    /// <summary>The kernel references no other Estr assembly.</summary>
    public static IReadOnlyList<string> KernelReferences(IReadOnlyList<AssemblyNode> nodes) =>
        nodes.Where(n => n.Name == "Estr.Kernel").SelectMany(n => n.References.Select(r => $"{n.Name} -> {r}")).ToList();

    /// <summary>Estr.Contracts.Abstractions references only Estr.Kernel.</summary>
    public static IReadOnlyList<string> AbstractionsReferences(IReadOnlyList<AssemblyNode> nodes) =>
        nodes.Where(n => n.Name == "Estr.Contracts.Abstractions")
            .SelectMany(n => n.References.Where(r => !string.Equals(r, "Estr.Kernel", StringComparison.Ordinal)).Select(r => $"{n.Name} -> {r}"))
            .ToList();

    /// <summary>A Contracts assembly that references any Estr assembly other than Estr.Kernel and Estr.Contracts.Abstractions (not Estr.Application, not another module's Contracts).</summary>
    public static IReadOnlyList<string> ContractsReferences(IReadOnlyList<AssemblyNode> nodes) =>
        nodes.Where(n => n.Kind == AssemblyKind.Contracts)
            .SelectMany(n => n.References.Where(r => r is not ("Estr.Kernel" or "Estr.Contracts.Abstractions")).Select(r => $"{n.Name} -> {r}"))
            .ToList();

    private static List<string> Edges(IReadOnlyList<AssemblyNode> nodes, Func<AssemblyNode, bool> from, Func<AssemblyNode, AssemblyNode, bool> forbidden)
    {
        var byName = nodes.ToDictionary(n => n.Name, StringComparer.Ordinal);
        return nodes.Where(from)
            .SelectMany(f => f.References.Where(byName.ContainsKey).Select(r => (From: f, To: byName[r])))
            .Where(e => forbidden(e.From, e.To))
            .Select(e => $"{e.From.Name} -> {e.To.Name}")
            .ToList();
    }

    // ---- FF-03 (namespaces inside one module assembly, and the kernel) ----

    /// <summary>
    /// Namespaces and types a Domain type may never use even though they sit under System or Microsoft.Extensions, which the allow-list admits by prefix.
    /// The domain is pure rules and values: no I/O, no machine environment, no threads, no process, no native code, no framework services.
    /// NetArchTest matches an entry as a namespace (and its child namespaces) or as the exact full name of one type, never as a free text prefix,
    /// so a family is listed as its namespace (System.IO, System.Net, System.Data...), or as each of its types. A P/Invoke declared with DllImport leaves no type reference in the IL
    /// (it is a method flag), so it is not seen by these entries; PInvokeViolations (below) covers it separately.
    /// </summary>
    private static readonly string[] DomainForbidden =
    [
        // Network: a rule never calls out; the outbox and connectors do (HEAD blocked System.Net.Http). Namespace, so Http, Sockets, Mail and Dns are all covered.
        "System.Net",
        "System.Net.Sockets",

        // Persistence belongs to Infrastructure: DbConnection, DbCommand, DataTable, DataSet.
        "System.Data",

        // All of System.IO: files, directories, paths, pipes, mapped files, ports, compression, and also Stream, StreamReader, StringReader. A rule receives its
        // inputs as data (Identity hands PasswordRules its common-password list as a CommonPasswords value loaded by Infrastructure); it never reads anything itself.
        "System.IO",

        // Processes and raw threads: a rule is synchronous and deterministic; concurrency is Application's.
        "System.Diagnostics.Process",
        "System.Diagnostics.ProcessStartInfo",
        "System.Threading.Thread",
        "System.Threading.ThreadPool",

        // Generating code at run time hides behaviour from every other check.
        "System.Reflection.Emit",

        // The native boundary: only the device agent and FFI cross it, never a rule. CollectionsMarshal and MemoryMarshal are managed span and list helpers that
        // the C# compiler itself emits for collection-expression spreads ([..a, ..b]); they are not native interop and stay allowed.
        "System.Runtime.InteropServices.Marshal",
        "System.Runtime.InteropServices.NativeLibrary",
        "System.Runtime.InteropServices.NativeMemory",
        "System.Runtime.InteropServices.GCHandle",
        "System.Runtime.InteropServices.SafeHandle",
        "System.Runtime.InteropServices.LibraryImportAttribute",
        "System.Runtime.InteropServices.ComImportAttribute",
        "System.Runtime.InteropServices.ComTypes",
        "System.Runtime.InteropServices.JavaScript",

        // Framework services (configuration, logging, DI) are wired in Application and Infrastructure; legacy configuration access likewise: a rule takes its policy as a parameter, dated and audited.
        "Microsoft.Extensions",
        "System.Configuration",

        // Machine name, variables, current directory, Exit: non-deterministic input. A member use is an IL reference to this type, so the block sees it.
        "System.Environment",

        // Certificate stores and keys are secrets handling, owned by Identity infrastructure.
        "System.Security.Cryptography.X509Certificates",
    ];

    /// <summary>
    /// Types in {module}.Domain that depend on anything beyond the BCL, Estr.Kernel and the Domain itself (allow-list), or that use a forbidden BCL family
    /// from <see cref="DomainForbidden"/> (block-list inside the allow-list: "System" admits every System.* by prefix). Domain depends on the kernel only (target-architecture section 4).
    /// A static use of Environment is an IL reference to the Environment type, so the block-list sees it.
    /// </summary>
    public static IReadOnlyList<string> DomainViolations(Types types, string module)
    {
        var domain = types.That().ResideInNamespace($"{module}.Domain");
        var outside = Failing(domain.Should().OnlyHaveDependenciesOn("System", "Estr.Kernel", $"{module}.Domain").GetResult());
        var forbidden = Failing(types.That().ResideInNamespace($"{module}.Domain").ShouldNot().HaveDependencyOnAny(DomainForbidden).GetResult());
        return outside.Union(forbidden, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
    }

    public static IReadOnlyList<string> ApplicationViolations(Types types, string module) =>
        Failing(types.That().ResideInNamespace($"{module}.Application")
            .ShouldNot().HaveDependencyOnAny($"{module}.Infrastructure", $"{module}.Api", "Estr.Persistence", "Estr.Web", "Npgsql", "Microsoft.AspNetCore")
            .GetResult());

    public static IReadOnlyList<string> InfrastructureViolations(Types types, string module) =>
        Failing(types.That().ResideInNamespace($"{module}.Infrastructure")
            .ShouldNot().HaveDependencyOn($"{module}.Api").GetResult());

    /// <summary>Interfaces of Estr.Kernel that return or take a Task or ValueTask: the kernel is values and synchronous vocabulary; async ports live in Estr.Contracts.Abstractions.</summary>
    public static IReadOnlyList<string> KernelPurityViolations(Types kernel) =>
        Failing(kernel.That().AreInterfaces().ShouldNot().HaveDependencyOn("System.Threading.Tasks").GetResult());

    private static List<string> Failing(NetArchTest.Rules.TestResult result) =>
        result.IsSuccessful ? [] : (result.FailingTypeNames ?? []).ToList();

    // ---- FF-03: no native entry point in the pure layers ----

    /// <summary>
    /// Methods declared as P/Invoke (<c>[DllImport] static extern</c>) among the given types. A P/Invoke is a method flag and an ImplMap row, not a type reference,
    /// so the dependency rules cannot see it; this reads the method definitions. The pure layers (Domain, Contracts, Contracts.Abstractions, Kernel) must have none.
    /// </summary>
    public static IReadOnlyList<string> PInvokeViolations(IEnumerable<Mono.Cecil.TypeDefinition> types) =>
        types.SelectMany(t => t.Methods.Where(m => m.IsPInvokeImpl).Select(m => $"{t.FullName}.{m.Name}")).Order(StringComparer.Ordinal).ToList();

    /// <summary>The types of an assembly to check: the whole assembly for a pure assembly, only {assembly}.Domain for a module.</summary>
    public static IReadOnlyList<string> PInvokeViolations(Mono.Cecil.ModuleDefinition module, AssemblyKind kind, string assemblyName)
    {
        var all = module.GetTypes();
        return kind switch
        {
            AssemblyKind.Module => PInvokeViolations(all.Where(t => (t.Namespace + ".").StartsWith($"{assemblyName}.Domain.", StringComparison.Ordinal))),
            AssemblyKind.Contracts => PInvokeViolations(all),
            _ when assemblyName is "Estr.Kernel" or "Estr.Contracts.Abstractions" => PInvokeViolations(all),
            _ => [],
        };
    }

    // ---- FF-04 ----

    /// <summary>Ce, Ca, I, A and D of every module. Ce counts the module's Estr references, Ca the assemblies that reference it. D is not defined (null) without any coupling.</summary>
    public static IReadOnlyList<ModuleMetric> Metrics(IReadOnlyList<AssemblyNode> nodes)
    {
        var result = new List<ModuleMetric>();
        foreach (var module in nodes.Where(n => n.Kind == AssemblyKind.Module))
        {
            var ce = module.References.Count;
            var ca = nodes.Count(n => n.References.Contains(module.Name, StringComparer.Ordinal));
            decimal? instability = ce + ca == 0 ? null : (decimal)ce / (ce + ca);
            var abstractness = module.TotalTypes == 0 ? 0m : (decimal)module.AbstractTypes / module.TotalTypes;
            decimal? distance = instability is null ? null : Math.Abs(abstractness + instability.Value - 1m);
            result.Add(new ModuleMetric(module.Name, ce, ca, instability, abstractness, distance));
        }

        return result;
    }

    /// <summary>Modules whose D is above the failure limit. A module with no coupling (D undefined) never fails.</summary>
    public static IReadOnlyList<ModuleMetric> DistanceFailures(IEnumerable<ModuleMetric> metrics) =>
        metrics.Where(m => m.Distance > DistanceFailAbove).ToList();

    public static IReadOnlyList<ModuleMetric> DistanceWarnings(IEnumerable<ModuleMetric> metrics) =>
        metrics.Where(m => m.Distance > DistanceWarnAbove && m.Distance <= DistanceFailAbove).ToList();
}
