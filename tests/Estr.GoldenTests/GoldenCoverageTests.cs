using System.Text.Json;
using Estr.Testing;

namespace Estr.GoldenTests;

/// <summary>
/// Every business rule of the phase 2 and 3 scope (golden/scope/phase-2-3.json) has a golden case file. A rule whose legacy test has not
/// been recorded yet (evidence "to_record") is listed by name as awaiting P0-9; it is expected to be missing and never hidden. A rule with
/// recorded evidence and no case file fails. ESTR_GOLDEN_COVERAGE_STRICT=1 (the P0-9 exit) fails on any missing rule. Every case file
/// is valid against golden/schema/case.schema.json (W7). The plan (MASTER-PLAN-2026-11-25 P0-8) names the scope file
/// docs/rebuild/phase23-scope.json; it lives at golden/scope/phase-2-3.json, and the scope's own source.plan must point at a real file.
/// These tests are blocking in CI (the contracts job runs them alone); the golden-case runs that wait for their slices are not.
/// </summary>
public sealed class GoldenCoverageTests(ITestOutputHelper output)
{
    private static readonly string GoldenDir = Path.Combine(RepoPaths.Root, "golden");

    /// <summary><c>RecordNote</c>: why a rule whose legacy test is recorded still awaits a recording that shows its behaviour (scope-sync NOT_OBSERVABLE).</summary>
    private sealed record ScopeRule(string Id, string Family, string Evidence, string Phase, string? RecordNote = null);

    private static List<ScopeRule> LoadScope()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(GoldenDir, "scope", "phase-2-3.json")));
        return doc.RootElement.GetProperty("rules").EnumerateArray()
            .Select(r => new ScopeRule(r.GetProperty("id").GetString()!, r.GetProperty("family").GetString()!, r.GetProperty("evidence").GetString()!, r.GetProperty("phase").GetString()!,
                r.TryGetProperty("record_note", out var note) ? note.GetString() : null))
            .ToList();
    }

    private void Say(string line)
    {
        output.WriteLine(line);
        Console.WriteLine(line);
    }

    [Fact]
    public void Every_rule_in_scope_has_a_case_file()
    {
        var scope = LoadScope();
        var cases = GoldenCase.LoadAll(GoldenDir).Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        var present = scope.Where(r => cases.Contains(r.Id)).ToList();
        var missing = scope.Except(present).ToList();
        var awaiting = missing.Where(r => r.Evidence == "to_record").ToList();
        var broken = missing.Where(r => r.Evidence != "to_record").ToList();

        Say($"loaded {cases.Count} cases; scope {scope.Count} rules");
        Say($"coverage: {present.Count}/{scope.Count}");
        Say($"awaiting P0-9 (legacy test not recorded yet, expected to be missing): {awaiting.Count}: {string.Join(", ", awaiting.Select(r => r.Id))}");
        Say($"recorded evidence without a case file: {broken.Count}{(broken.Count > 0 ? ": " + string.Join(", ", broken.Select(r => r.Id)) : string.Empty)}");

        Assert.True(broken.Count == 0, $"rules with recorded evidence and no case file: {string.Join(", ", broken.Select(r => r.Id))}");
        if (Environment.GetEnvironmentVariable("ESTR_GOLDEN_COVERAGE_STRICT") == "1")
        {
            Assert.True(missing.Count == 0, $"coverage {present.Count}/{scope.Count}; still missing: {string.Join(", ", missing.Select(r => r.Id))}");
        }
    }

    [Fact]
    public void Every_case_file_is_valid_against_the_case_schema()
    {
        var validator = new CaseSchemaValidator(File.ReadAllText(Path.Combine(GoldenDir, "schema", "case.schema.json")));
        var files = Directory.EnumerateFiles(GoldenDir, "*.case.yaml", SearchOption.AllDirectories).Order(StringComparer.Ordinal).ToList();
        var problems = files.SelectMany(f => validator.Validate(File.ReadAllText(f)).Select(e => $"{Path.GetRelativePath(GoldenDir, f)}: {e}")).ToList();
        Say($"schema: {files.Count - files.Count(f => problems.Any(p => p.StartsWith(Path.GetRelativePath(GoldenDir, f) + ":", StringComparison.Ordinal)))}/{files.Count} case files valid against case.schema.json");
        Assert.True(files.Count > 0, "no case file found");
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void The_schema_check_rejects_a_case_that_checks_nothing_or_breaks_a_rule()
    {
        var validator = new CaseSchemaValidator(File.ReadAllText(Path.Combine(GoldenDir, "schema", "case.schema.json")));
        const string Head = """
            id: BR-X01
            title: t
            source: { rule: r }
            actors:
              a: { job: j, place: "company:C-1" }

            """;
        static string Case(string when, string extra = "") => Head + "when:" + Environment.NewLine + "  - " + when + Environment.NewLine + "then: []" + Environment.NewLine + extra;
        Assert.Empty(validator.Validate(Case("{ as: a, do: m.e.create, expect_error: { status: 422, code: m.x } }")));
        Assert.Contains(validator.Validate(Case("{ as: a, do: m.e.create }")), e => e.Contains("any of the given schemas", StringComparison.Ordinal));
        Assert.NotEmpty(validator.Validate(Case("{ as: a, do: m.e.create, expect_error: { status: 409 } }")));
        Assert.NotEmpty(validator.Validate(Case("{ as: a, do: m.e.create, surprise: 1, expect: { x: 1 } }")));
        Assert.NotEmpty(validator.Validate(Case("{ as: a, do: m.e.create, expect: { x: 1 } }",
            "evidence: { kind: recorded, trace: t, test: t, lines: [1], expectations: [ { where: \"when[0]\", line: 1, kind: value } ] }")));
    }

    /// <summary>
    /// P0-10: one BR-REQ case per chapter of docs/requirements-v2.md ("## N." or "## N-ب."). Reports the coverage; with
    /// ESTR_GOLDEN_COVERAGE_STRICT=1 every chapter must have its case (the gate at the end of P0-10). A case must name an existing chapter.
    /// </summary>
    [Fact]
    public void Every_requirements_chapter_has_a_case()
    {
        var chapters = File.ReadAllLines(Path.Combine(RepoPaths.Root, "docs", "requirements-v2.md"))
            .Select(l => System.Text.RegularExpressions.Regex.Match(l, @"^## (\d+)(-ب)?\. "))
            .Where(m => m.Success)
            .Select(m => m.Groups[1].Value.PadLeft(2, '0') + (m.Groups[2].Success ? "B" : string.Empty))
            .ToList();
        var cases = GoldenCase.LoadAll(GoldenDir).Where(c => c.Id.StartsWith("BR-REQ-", StringComparison.Ordinal))
            .Select(c => c.Id["BR-REQ-".Length..]).ToHashSet(StringComparer.Ordinal);
        var missing = chapters.Where(c => !cases.Contains(c)).ToList();
        var unknown = cases.Where(c => !chapters.Contains(c)).ToList();

        Say($"requirements: {chapters.Count - missing.Count}/{chapters.Count} chapters have a case; missing: {string.Join(", ", missing)}");
        Assert.True(unknown.Count == 0, $"BR-REQ cases for chapters that do not exist: {string.Join(", ", unknown)}");
        if (Environment.GetEnvironmentVariable("ESTR_GOLDEN_COVERAGE_STRICT") == "1")
        {
            Assert.True(missing.Count == 0, $"chapters without a case: {string.Join(", ", missing)}");
        }
    }

    [Fact]
    public void A_decision_case_needs_its_decisions_and_a_behaviour_case_cannot_carry_them()
    {
        var validator = new CaseSchemaValidator(File.ReadAllText(Path.Combine(GoldenDir, "schema", "case.schema.json")));
        const string Head = """
            id: BR-REQ-14
            title: t
            source: { rule: r }
            actors: {}

            """;
        var nl = Environment.NewLine;
        var decided = Head + "kind: decision" + nl + "decision:" + nl + "  source: docs/requirements-v2.md#14" + nl
            + "  items:" + nl + "    - { topic: t, answer: a, status: decided, where: docs/adr/ADR-018.md }" + nl;
        Assert.Empty(validator.Validate(decided));
        Assert.NotEmpty(validator.Validate(Head + "kind: decision" + nl));                                            // no decision block
        Assert.NotEmpty(validator.Validate(decided.Replace("status: decided", "status: maybe", StringComparison.Ordinal))); // status outside the enum
        Assert.NotEmpty(validator.Validate(Head + "when: []" + nl + "then: []" + nl + "decision: { source: s, items: [ { topic: t, status: open } ] }" + nl)); // a behaviour case may not carry one
        Assert.NotEmpty(validator.Validate(Head));                                                                          // a behaviour case needs when and then
    }

    [Fact]
    public void The_scope_names_a_plan_that_exists()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(GoldenDir, "scope", "phase-2-3.json")));
        var plan = doc.RootElement.GetProperty("source").GetProperty("plan").GetString()!.Split('#')[0];
        Assert.True(File.Exists(Path.Combine(RepoPaths.Root, plan)), $"scope source.plan {plan} does not exist");
    }

    [Fact]
    public void Scope_matches_the_recorded_index()
    {
        using var index = JsonDocument.Parse(File.ReadAllText(Path.Combine(GoldenDir, "_recorded", "index.json")));
        var recorded = index.RootElement.GetProperty("rules").EnumerateArray()
            .Where(r => r.GetProperty("recorded").GetBoolean()).Select(r => r.GetProperty("id").GetString()!).ToHashSet(StringComparer.Ordinal);
        var cases = GoldenCase.LoadAll(GoldenDir).Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var rule in LoadScope())
        {
            var isRecorded = recorded.Contains(rule.Id);
            // The one exception: a recorded test whose behaviour no recorded HTTP step shows (BR-AU02) stays to_record, says why, and has no case.
            if (isRecorded && rule.Evidence == "to_record" && !string.IsNullOrWhiteSpace(rule.RecordNote))
            {
                Assert.False(cases.Contains(rule.Id), $"{rule.Id}: held as not observable ({rule.RecordNote}) yet a case file exists");
                continue;
            }

            Assert.True(isRecorded == (rule.Evidence != "to_record"), $"{rule.Id}: scope says evidence {rule.Evidence} but the recorded index says recorded={isRecorded}; re-run the scope sync");
        }
    }

    [Fact]
    public void Every_case_of_the_scope_is_complete()
    {
        var scope = LoadScope().ToDictionary(r => r.Id, StringComparer.Ordinal);
        var problems = new List<string>();
        foreach (var c in GoldenCase.LoadAll(GoldenDir).Where(c => scope.ContainsKey(c.Id)))
        {
            problems.AddRange(Problems(c).Select(p => $"{c.File}: {p}"));
        }

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    private static IEnumerable<string> Problems(GoldenCase c)
    {
        if (c.When.Count == 0)
        {
            yield return "no step";
        }

        var checks = c.When.Count(s => s.Expect is not null || s.ExpectError is not null) + c.Then.Count + c.Refusals.Count;
        if (checks == 0)
        {
            yield return "checks nothing";
        }

        foreach (var s in c.When.Where(s => !c.Actors.ContainsKey(s.As)))
        {
            yield return $"step {s.Do}: actor {s.As} is not declared";
        }

        if (string.IsNullOrWhiteSpace(c.ApprovedBy))
        {
            yield return "approved_by is missing";
        }

        if ((c.Status is "new_behaviour" or "needs_example") && c.Difference is null)
        {
            yield return $"status {c.Status} needs a difference block that says why";
        }

        if (c.Evidence is null || !c.Evidence.TryGetValue("trace", out var trace) || !File.Exists(Path.Combine(RepoPaths.Root, trace?.ToString() ?? string.Empty)))
        {
            yield return "evidence.trace is missing or the trace file does not exist";
        }
    }
}
