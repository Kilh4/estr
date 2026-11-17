using System.Globalization;

namespace Estr.Testing;

public enum GoldenVerdict
{
    Passed,
    Failed,
    NotBuilt,
    NeedsExample,
}

public sealed record GoldenResult(GoldenCase Case, GoldenVerdict Verdict, IReadOnlyList<string> Problems);

/// <summary>Executes a command or query of a golden case against the real system and returns what it answered.</summary>
public interface IGoldenDriver
{
    /// <summary>The operations ("procurement.purchase_order.create", "workflow.approve", queries) this driver can run.</summary>
    IReadOnlySet<string> Operations { get; }

    Task<GoldenAnswer> ExecuteAsync(string actor, string operation, IReadOnlyDictionary<string, object?> arguments, string? idempotencyKey, CancellationToken cancellationToken);
}

public sealed record GoldenAnswer(int Status, IReadOnlyDictionary<string, object?> Body, string? ErrorCode);

/// <summary>
/// Runs golden cases (FF-08). A case whose operations have no driver yet is reported NotBuilt with the missing names, so the
/// suite fails clearly until the slice that owns it is built. Values are compared as text, never as floating point.
/// </summary>
public sealed class GoldenCaseRunner(IEnumerable<IGoldenDriver> drivers)
{
    private readonly IReadOnlyList<IGoldenDriver> drivers = drivers.ToList();

    public async Task<GoldenResult> RunAsync(GoldenCase golden, CancellationToken cancellationToken)
    {
        if (string.Equals(golden.Status, "needs_example", StringComparison.Ordinal))
        {
            return new GoldenResult(golden, GoldenVerdict.NeedsExample, ["status: needs_example — the rule has no worked example yet"]);
        }

        var operations = golden.When.Select(s => s.Do)
            .Concat(golden.Then.Select(c => c.Query))
            .Concat(golden.Refusals.Select(r => r.Do))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var missing = operations.Where(op => drivers.All(d => !d.Operations.Contains(op))).ToList();
        if (missing.Count > 0)
        {
            return new GoldenResult(golden, GoldenVerdict.NotBuilt, missing.Select(m => $"not built: {m}").ToList());
        }

        var saved = new Dictionary<string, object?>(StringComparer.Ordinal);
        var problems = new List<string>();
        foreach (var step in golden.When)
        {
            GoldenAnswer? first = null;
            for (var i = 0; i < Math.Max(1, step.Repeat); i++)
            {
                var answer = await Driver(step.Do).ExecuteAsync(step.As, step.Do, Resolve(step.With, saved), step.IdempotencyKey, cancellationToken);
                if (answer.Status >= 400)
                {
                    problems.Add($"{step.Do} as {step.As}: refused with {answer.Status} {answer.ErrorCode}");
                }

                if (first is null)
                {
                    first = answer;
                }
                else if (!SameBody(first.Body, answer.Body))
                {
                    problems.Add($"{step.Do}: repeat {i + 1} with the same idempotency key answered differently");
                }
            }

            if (step.SaveAs is not null && first is not null && first.Body.TryGetValue("id", out var id))
            {
                saved[step.SaveAs] = id;
            }
        }

        foreach (var check in golden.Then)
        {
            var answer = await Driver(check.Query).ExecuteAsync(check.As, check.Query, Resolve(check.With, saved), null, cancellationToken);
            foreach (var (key, expected) in check.Expect)
            {
                var actual = answer.Body.TryGetValue(key, out var a) ? a : null;
                if (!string.Equals(Text(expected), Text(actual), StringComparison.Ordinal))
                {
                    problems.Add($"{check.Query}.{key}: expected {Text(expected)}, got {Text(actual)}");
                }
            }
        }

        foreach (var refusal in golden.Refusals)
        {
            var answer = await Driver(refusal.Do).ExecuteAsync(refusal.As, refusal.Do, Resolve(refusal.With, saved), null, cancellationToken);
            if (refusal.ExpectError.TryGetValue("status", out var status) && !string.Equals(Text(status), answer.Status.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal))
            {
                problems.Add($"refusal {refusal.Do} as {refusal.As}: expected {Text(status)}, got {answer.Status}");
            }

            if (refusal.ExpectError.TryGetValue("code", out var code) && !string.Equals(Text(code), answer.ErrorCode, StringComparison.Ordinal))
            {
                problems.Add($"refusal {refusal.Do} as {refusal.As}: expected code {Text(code)}, got {answer.ErrorCode}");
            }
        }

        return new GoldenResult(golden, problems.Count == 0 ? GoldenVerdict.Passed : GoldenVerdict.Failed, problems);
    }

    private IGoldenDriver Driver(string operation) => drivers.First(d => d.Operations.Contains(operation));

    private static Dictionary<string, object?> Resolve(Dictionary<string, object?> arguments, Dictionary<string, object?> saved) =>
        arguments.ToDictionary(
            kv => kv.Key,
            kv => kv.Value is string s && s.StartsWith('$') && saved.TryGetValue(s[1..], out var v) ? v : kv.Value,
            StringComparer.Ordinal);

    private static bool SameBody(IReadOnlyDictionary<string, object?> a, IReadOnlyDictionary<string, object?> b) =>
        a.Count == b.Count && a.All(kv => b.TryGetValue(kv.Key, out var v) && string.Equals(Text(kv.Value), Text(v), StringComparison.Ordinal));

    private static string Text(object? value) => value switch
    {
        null => "null",
        IEnumerable<object?> list when value is not string => "[" + string.Join(",", list.Select(Text)) + "]",
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? "null",
    };
}
