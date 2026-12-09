using System.Reflection;
using System.Runtime.CompilerServices;
using Estr.Testing;

namespace Estr.ArchitectureTests;

/// <summary>The production assemblies under test, loaded from the test output folder. Tests, test support and the build-time analyzers are excluded.</summary>
internal static class EstrAssemblies
{
    private static readonly Lazy<IReadOnlyList<Assembly>> Loaded = new(() =>
        Directory.EnumerateFiles(AppContext.BaseDirectory, "Estr.*.dll")
            .Select(Path.GetFileNameWithoutExtension)
            .Where(n => n is not null && !n.EndsWith("Tests", StringComparison.Ordinal) && !string.Equals(n, "Estr.Testing", StringComparison.Ordinal) && !string.Equals(n, "Estr.Analyzers", StringComparison.Ordinal))
            .Select(n => Assembly.Load(n!))
            .Concat([Assembly.Load("Estr.Api"), Assembly.Load("Estr.Worker")])
            .DistinctBy(a => a.GetName().Name)
            .OrderBy(a => a.GetName().Name, StringComparer.Ordinal)
            .ToList());

    public static IReadOnlyList<Assembly> All => Loaded.Value;

    public static string Name(Assembly a) => a.GetName().Name!;

    /// <summary>A module is a Platform or business module assembly; its Contracts project is its published face.</summary>
    public static bool IsModule(Assembly a) => FitnessRules.Classify(Name(a)) == AssemblyKind.Module;

    public static bool IsContracts(Assembly a) => FitnessRules.Classify(Name(a)) == AssemblyKind.Contracts;

    public static IEnumerable<Assembly> Modules => All.Where(IsModule);

    public static IReadOnlyList<string> EstrReferences(Assembly a) =>
        a.GetReferencedAssemblies().Select(r => r.Name!).Where(n => n.StartsWith("Estr.", StringComparison.Ordinal)).Distinct(StringComparer.Ordinal).ToList();

    /// <summary>The loaded assemblies as the pure graph the fitness rules work on.</summary>
    public static IReadOnlyList<AssemblyNode> Nodes => All.Select(ToNode).ToList();

    public static AssemblyNode ToNode(Assembly a)
    {
        var types = a.GetTypes().Where(t => !t.IsDefined(typeof(CompilerGeneratedAttribute), false) && !t.Name.StartsWith('<')).ToList();
        var abstractTypes = types.Count(t => t.IsInterface || (t.IsAbstract && !t.IsSealed));
        return new AssemblyNode(Name(a), EstrReferences(a), abstractTypes, types.Count);
    }

    public static string RepoRoot => RepoPaths.Root;
}
