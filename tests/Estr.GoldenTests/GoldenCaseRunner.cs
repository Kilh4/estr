namespace Estr.GoldenTests;

/// <summary>Operations the new system can execute today. Empty in phase 0 by design.</summary>
public static class OperationCatalog
{
    public static readonly IReadOnlySet<string> Implemented = new HashSet<string>(StringComparer.Ordinal);
}

public sealed record GoldenCase(string File, string Id, string Status, IReadOnlyList<string> Operations);

public sealed record GoldenReport(IReadOnlyList<string> Lines, int Passed, int Failed, int Pending, int Total);

public static class GoldenCaseRunner
{
    public static string FindRepoRoot(string start)
    {
        var dir = new DirectoryInfo(start);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Estr.sln")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Estr.sln not found above " + start);
    }

    public static GoldenReport Run(string goldenDirectory, IReadOnlySet<string> implemented)
    {
        ArgumentNullException.ThrowIfNull(implemented);
        var cases = Directory.GetFiles(goldenDirectory, "*.case.yaml", SearchOption.AllDirectories)
            .Where(f => !Path.GetFileName(f).StartsWith("EXAMPLE", StringComparison.Ordinal)) // illustrative shape only
            .OrderBy(f => f, StringComparer.Ordinal)
            .Select(f => Read(f, goldenDirectory))
            .ToList();

        var lines = new List<string>();
        int passed = 0, failed = 0, pending = 0;
        foreach (var c in cases)
        {
            if (string.Equals(c.Status, "needs_example", StringComparison.Ordinal))
            {
                pending++;
                lines.Add($"PENDING {c.Id} ({c.File}): needs a computed example signed by its owner");
                continue;
            }

            var missing = c.Operations.Where(o => !implemented.Contains(o)).Distinct(StringComparer.Ordinal).ToList();
            if (missing.Count > 0)
            {
                failed++;
                lines.Add($"FAIL {c.Id} ({c.File}): not built yet — no handler for {string.Join(", ", missing)}");
            }
            else
            {
                // Reached only when every operation exists; execution against the API is added in phase 1.
                failed++;
                lines.Add($"FAIL {c.Id} ({c.File}): operations exist but execution through the API is not wired yet");
            }
        }

        return new GoldenReport(lines, passed, failed, pending, cases.Count);
    }

    /// <summary>Reads the case id, status and every `do:` / `query:` operation. Not a general YAML parser.</summary>
    public static GoldenCase Read(string path, string goldenDirectory)
    {
        string id = "?", status = "?";
        var ops = new List<string>();
        foreach (var raw in File.ReadLines(path))
        {
            var line = raw.Trim();
            if (line.StartsWith('#'))
            {
                continue;
            }

            if (line.StartsWith('-'))
            {
                line = line[1..].TrimStart();
            }

            if (raw.StartsWith("id:", StringComparison.Ordinal))
            {
                id = Value(line);
            }
            else if (raw.StartsWith("status:", StringComparison.Ordinal))
            {
                status = Value(line);
            }
            else if (line.StartsWith("do:", StringComparison.Ordinal) || line.StartsWith("query:", StringComparison.Ordinal))
            {
                ops.Add(Value(line));
            }
        }

        return new GoldenCase(Path.GetRelativePath(goldenDirectory, path), id, status, ops);
    }

    private static string Value(string line) => line[(line.IndexOf(':', StringComparison.Ordinal) + 1)..].Trim();
}
