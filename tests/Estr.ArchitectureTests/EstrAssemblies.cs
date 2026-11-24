using System.Reflection;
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
            .Concat([typeof(Program).Assembly])
            .DistinctBy(a => a.GetName().Name)
            .OrderBy(a => a.GetName().Name, StringComparer.Ordinal)
            .ToList());

    public static IReadOnlyList<Assembly> All => Loaded.Value;

    public static string Name(Assembly a) => a.GetName().Name!;

    /// <summary>A module is a Platform or business module assembly; its Contracts project is its published face.</summary>
    public static bool IsModule(Assembly a) =>
        (Name(a).StartsWith("Estr.Platform.", StringComparison.Ordinal) || Name(a).StartsWith("Estr.Modules.", StringComparison.Ordinal))
        && !Name(a).EndsWith(".Contracts", StringComparison.Ordinal);

    public static bool IsContracts(Assembly a) => Name(a).EndsWith(".Contracts", StringComparison.Ordinal);

    public static IEnumerable<Assembly> Modules => All.Where(IsModule);

    public static IReadOnlyList<string> EstrReferences(Assembly a) =>
        a.GetReferencedAssemblies().Select(r => r.Name!).Where(n => n.StartsWith("Estr.", StringComparison.Ordinal)).Distinct(StringComparer.Ordinal).ToList();

    public static string RepoRoot => RepoPaths.Root;
}
