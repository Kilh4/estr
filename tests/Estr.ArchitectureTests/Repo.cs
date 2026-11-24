using System.Xml.Linq;

namespace Estr.ArchitectureTests;

public enum Layer
{
    BuildingBlock,
    Domain,
    Contracts,
    Application,
    Infrastructure,
    Api,
    Host,
    Client,
    Integration,

    /// <summary>A src project whose name and folder match no rule. FF-03 fails on it, so nothing escapes the checks.</summary>
    Unclassified,
}

/// <summary>A project of the repository with its declared project references.</summary>
public sealed record ProjectNode(string Name, string Module, Layer Layer, IReadOnlyList<string> References, string Path);

/// <summary>Reads every src/**/*.csproj. Declared references are checked (the compiler drops unused ones from IL).</summary>
public static class Repo
{
    public static readonly IReadOnlySet<string> BuildingBlocks = new HashSet<string>(StringComparer.Ordinal)
    {
        "Estr.Kernel", "Estr.Application", "Estr.Persistence", "Estr.Messaging", "Estr.Web", "Estr.Testing",
    };

    private static readonly string[] Layers = ["Domain", "Contracts", "Application", "Infrastructure", "Api"];

    public static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Estr.sln")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Estr.sln not found above " + AppContext.BaseDirectory);
    }

    public static IReadOnlyList<ProjectNode> SourceProjects()
    {
        var src = Path.Combine(Root(), "src");
        return Directory.GetFiles(src, "*.csproj", SearchOption.AllDirectories)
            .Select(Parse)
            .Where(p => p is not null)
            .Select(p => p!)
            .OrderBy(p => p.Name, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>Classifies a src project by folder and name. Returns null only for test projects.</summary>
    public static (string Module, Layer Layer)? Classify(string name, string? path = null)
    {
        if (name.EndsWith(".Tests", StringComparison.Ordinal))
        {
            return null;
        }

        if (BuildingBlocks.Contains(name))
        {
            return (name, Layer.BuildingBlock);
        }

        var p = (path ?? string.Empty).Replace('\\', '/');
        if (p.Contains("/src/Hosts/", StringComparison.Ordinal))
        {
            return (name, Layer.Host);
        }

        if (p.Contains("/src/Clients/", StringComparison.Ordinal))
        {
            return (name, Layer.Client);
        }

        if (p.Contains("/src/Integrations/", StringComparison.Ordinal))
        {
            return (name, Layer.Integration);
        }

        if (!name.StartsWith("Estr.", StringComparison.Ordinal))
        {
            return (name, Layer.Unclassified);
        }

        foreach (var layer in Layers)
        {
            var suffix = "." + layer;
            if (name.EndsWith(suffix, StringComparison.Ordinal))
            {
                var module = name["Estr.".Length..^suffix.Length];
                if (module.Length > 0)
                {
                    return (module, Enum.Parse<Layer>(layer));
                }
            }
        }

        return (name, Layer.Unclassified);
    }

    private static ProjectNode? Parse(string csproj)
    {
        var name = Path.GetFileNameWithoutExtension(csproj);
        var kind = Classify(name, csproj);
        if (kind is null)
        {
            return null;
        }

        var refs = XDocument.Load(csproj).Descendants("ProjectReference")
            .Select(e => (string?)e.Attribute("Include"))
            .Where(i => i is not null)
            .Select(i => Path.GetFileNameWithoutExtension(i!.Replace('\\', '/')))
            .ToList();
        return new ProjectNode(name, kind.Value.Module, kind.Value.Layer, refs, csproj);
    }
}
