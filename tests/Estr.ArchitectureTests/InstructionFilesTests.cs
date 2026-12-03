namespace Estr.ArchitectureTests;

/// <summary>
/// FF-26 (T14, owner 2026-12-03): the files agents read on every session stay short, and no document repeats a topic that already has
/// a reference. Size limit 20 KB (20,480 bytes) for the hand-off, the board and every agent instruction file. A repeated topic is
/// detected as two Markdown files under docs/ (or two SKILL.md files) with the same first-level title.
/// </summary>
public sealed class InstructionFilesTests
{
    public const int LimitBytes = 20 * 1024;

    private static string Root => EstrAssemblies.RepoRoot;

    /// <summary>The files an agent reads as instructions. Globs are resolved under the repository root.</summary>
    public static IEnumerable<string> InstructionFiles(string root)
    {
        string[] fixedFiles =
        [
            "AGENTS.md", "CLAUDE.md", "GEMINI.md", "docs/rebuild/HANDOFF.md", "docs/rebuild/BOARD.md",
            "docs/engineering/model-routing.md", "docs/engineering/engineering-rules.md", "docs/engineering/spec-template.md",
        ];
        foreach (var f in fixedFiles.Where(f => File.Exists(Path.Combine(root, f))))
        {
            yield return f;
        }

        var skills = Path.Combine(root, ".claude", "skills");
        if (Directory.Exists(skills))
        {
            foreach (var f in Directory.EnumerateFiles(skills, "SKILL.md", SearchOption.AllDirectories))
            {
                yield return Path.GetRelativePath(root, f).Replace('\\', '/');
            }
        }
    }

    public static IReadOnlyList<string> Oversized(string root, int limit = LimitBytes) =>
        InstructionFiles(root).Select(f => (f, Size: new FileInfo(Path.Combine(root, f)).Length))
            .Where(x => x.Size > limit).Select(x => $"{x.f}: {x.Size} bytes (limit {limit})").ToList();

    public static IReadOnlyList<string> RepeatedTopics(IEnumerable<(string Path, string Text)> docs) =>
        docs.Select(d => (d.Path, Title: d.Text.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith("# ", StringComparison.Ordinal))))
            .Where(d => d.Title is not null)
            .GroupBy(d => d.Title!.ToLowerInvariant())
            .Where(g => g.Count() > 1)
            .Select(g => $"same title «{g.First().Title![2..]}» in {string.Join(", ", g.Select(x => x.Path).Order(StringComparer.Ordinal))}")
            .ToList();

    private static IEnumerable<(string Path, string Text)> Docs(string root) =>
        Directory.EnumerateFiles(Path.Combine(root, "docs"), "*.md", SearchOption.AllDirectories)
            .Select(f => (Path.GetRelativePath(root, f).Replace('\\', '/'), File.ReadAllText(f)));

    [Fact]
    public void FF26_instruction_files_and_the_hand_off_stay_under_20_KB()
    {
        Assert.Contains("docs/rebuild/HANDOFF.md", InstructionFiles(Root));
        Assert.Contains("AGENTS.md", InstructionFiles(Root));
        Assert.Empty(Oversized(Root));
    }

    [Fact]
    public void FF26_no_document_repeats_a_topic_that_already_has_a_reference() =>
        Assert.Empty(RepeatedTopics(Docs(Root)));

    // ---- self-tests ----

    [Fact]
    public void FF26_flags_a_file_over_the_limit()
    {
        var dir = Directory.CreateTempSubdirectory("estr-ff26-");
        try
        {
            File.WriteAllText(Path.Combine(dir.FullName, "AGENTS.md"), new string('x', LimitBytes + 1));
            Directory.CreateDirectory(Path.Combine(dir.FullName, "docs", "rebuild"));
            File.WriteAllText(Path.Combine(dir.FullName, "docs", "rebuild", "HANDOFF.md"), "short");
            Assert.Equal(["AGENTS.md: 20481 bytes (limit 20480)"], Oversized(dir.FullName));
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [Fact]
    public void FF26_flags_two_documents_with_the_same_title_and_ignores_different_ones()
    {
        Assert.Single(RepeatedTopics([("docs/a.md", "# Sessions\ntext"), ("docs/b/c.md", "intro\n# sessions\n")]));
        Assert.Empty(RepeatedTopics([("docs/a.md", "# Sessions"), ("docs/b.md", "# Session devices")]));
    }
}
