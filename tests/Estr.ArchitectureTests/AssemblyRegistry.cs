namespace Estr.ArchitectureTests;

/// <summary>What an Estr.* production assembly is. Every assembly must be exactly one of these; <see cref="Unclassified"/> fails FF-03.</summary>
public enum AssemblyKind
{
    Unclassified,
    BuildingBlock,
    Host,
    Client,
    Module,
    Contracts,
    Integration,
}

/// <summary>
/// The one table that says what each production assembly is, including those planned but not yet built (docs/target-architecture.md §3).
/// A new assembly is classified by adding ONE line here; the fitness rules never change. An assembly that matches no line is Unclassified and fails FF-03.
/// A pattern is an exact name, or a name with '*' standing for any run of characters; the first matching line wins, so the specific lines come first.
/// </summary>
internal static class AssemblyRegistry
{
    public static readonly IReadOnlyList<(string Pattern, AssemblyKind Kind)> Lines =
    [
        // Building blocks: depend inward only, never on a module, host or client.
        ("Estr.Kernel", AssemblyKind.BuildingBlock),
        ("Estr.Contracts.Abstractions", AssemblyKind.BuildingBlock),
        ("Estr.Application", AssemblyKind.BuildingBlock),
        ("Estr.Persistence", AssemblyKind.BuildingBlock),
        ("Estr.Messaging", AssemblyKind.BuildingBlock),
        ("Estr.Web", AssemblyKind.BuildingBlock),
        ("Estr.Testing", AssemblyKind.BuildingBlock),

        // Hosts compose everything.
        ("Estr.Api", AssemblyKind.Host),
        ("Estr.Worker", AssemblyKind.Host),
        ("Estr.AiWorker", AssemblyKind.Host),
        ("Estr.Migrator", AssemblyKind.Host),
        ("Estr.Hub", AssemblyKind.Host),

        // Clients talk to the API only.
        ("Estr.ApiClient", AssemblyKind.Client),
        ("Estr.Desktop", AssemblyKind.Client),

        // Integrations (external adapters): the published face first, then the adapter.
        ("Estr.Integrations.*.Contracts", AssemblyKind.Contracts),
        ("Estr.Integrations.*", AssemblyKind.Integration),

        // Business and platform modules: the published face first, then the module.
        ("Estr.Platform.*.Contracts", AssemblyKind.Contracts),
        ("Estr.Modules.*.Contracts", AssemblyKind.Contracts),
        ("Estr.Platform.*", AssemblyKind.Module),
        ("Estr.Modules.*", AssemblyKind.Module),
    ];

    public static AssemblyKind Classify(string name)
    {
        foreach (var (pattern, kind) in Lines)
        {
            if (Matches(pattern, name))
            {
                return kind;
            }
        }

        return AssemblyKind.Unclassified;
    }

    private static bool Matches(string pattern, string name)
    {
        var star = pattern.IndexOf('*', StringComparison.Ordinal);
        if (star < 0)
        {
            return string.Equals(pattern, name, StringComparison.Ordinal);
        }

        var head = pattern[..star];
        var tail = pattern[(star + 1)..];
        return name.Length > head.Length + tail.Length && name.StartsWith(head, StringComparison.Ordinal) && name.EndsWith(tail, StringComparison.Ordinal);
    }
}
