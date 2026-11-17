using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace Estr.Testing;

/// <summary>A golden case (golden/schema/case.schema.json): one business rule proven by a worked example.</summary>
public sealed class GoldenCase
{
    public string Id { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string Status { get; set; } = "recorded";

    public Dictionary<string, object?> Source { get; set; } = [];

    public Dictionary<string, Dictionary<string, object?>> Actors { get; set; } = [];

    public List<Dictionary<string, object?>> Given { get; set; } = [];

    public List<GoldenStep> When { get; set; } = [];

    public List<GoldenCheck> Then { get; set; } = [];

    public List<GoldenRefusal> Refusals { get; set; } = [];

    public Dictionary<string, object?>? Difference { get; set; }

    /// <summary>Path relative to golden/.</summary>
    [YamlIgnore]
    public string File { get; set; } = string.Empty;

    public override string ToString() => $"{Id} ({File})";

    public static IReadOnlyList<GoldenCase> LoadAll(string goldenDirectory)
    {
        var deserializer = new DeserializerBuilder().WithNamingConvention(UnderscoredNamingConvention.Instance).IgnoreUnmatchedProperties().Build();
        var cases = new List<GoldenCase>();
        foreach (var path in Directory.EnumerateFiles(goldenDirectory, "*.case.yaml", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            var name = Path.GetFileName(path);
            if (name.StartsWith("EXAMPLE", StringComparison.Ordinal))
            {
                continue; // illustrative only, not a recorded rule
            }

            var c = deserializer.Deserialize<GoldenCase>(System.IO.File.ReadAllText(path));
            c.File = Path.GetRelativePath(goldenDirectory, path).Replace('\\', '/');
            cases.Add(c);
        }

        return cases;
    }
}

public sealed class GoldenStep
{
    public string As { get; set; } = string.Empty;

    public string Do { get; set; } = string.Empty;

    public Dictionary<string, object?> With { get; set; } = [];

    public string? SaveAs { get; set; }

    public string? IdempotencyKey { get; set; }

    public int Repeat { get; set; } = 1;
}

public sealed class GoldenCheck
{
    public string As { get; set; } = string.Empty;

    public string Query { get; set; } = string.Empty;

    public Dictionary<string, object?> With { get; set; } = [];

    public Dictionary<string, object?> Expect { get; set; } = [];
}

public sealed class GoldenRefusal
{
    public string As { get; set; } = string.Empty;

    public string Do { get; set; } = string.Empty;

    public Dictionary<string, object?> With { get; set; } = [];

    public Dictionary<string, object?> ExpectError { get; set; } = [];
}
