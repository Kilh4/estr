using System.Globalization;

namespace Estr.Testing;

public enum GoldenVerdict
{
    Passed,
    Failed,
    NotBuilt,
    NeedsExample,

    /// <summary>A decision-register case (kind: decision): no behaviour to run; it records what the owner decided or still has to decide.</summary>
    Decision,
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
        if (string.Equals(golden.Kind, "decision", StringComparison.Ordinal))
        {
            return new GoldenResult(golden, GoldenVerdict.Decision, ["kind: decision — a decision-register case; nothing to run"]);
        }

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
                if (step.ExpectError is not null)
                {
                    CheckRefusal(problems, step.Do, step.As, step.ExpectError, answer);
                }
                else if (answer.Status >= 400)
                {
                    problems.Add($"{step.Do} as {step.As}: refused with {answer.Status} {answer.ErrorCode}");
                }

                if (step.Expect is not null)
                {
                    CheckFields(problems, step.Do, step.Expect, answer);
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
            CheckFields(problems, check.Query, check.Expect, answer);
        }

        foreach (var refusal in golden.Refusals)
        {
            var answer = await Driver(refusal.Do).ExecuteAsync(refusal.As, refusal.Do, Resolve(refusal.With, saved), null, cancellationToken);
            CheckRefusal(problems, refusal.Do, refusal.As, refusal.ExpectError, answer);
        }

        return new GoldenResult(golden, problems.Count == 0 ? GoldenVerdict.Passed : GoldenVerdict.Failed, problems);
    }

    private static void CheckFields(List<string> problems, string operation, IReadOnlyDictionary<string, object?> expect, GoldenAnswer answer)
    {
        foreach (var (key, expected) in expect)
        {
            var actual = answer.Body.TryGetValue(key, out var a) ? a : null;
            if (!string.Equals(Text(expected), Text(actual), StringComparison.Ordinal))
            {
                problems.Add($"{operation}.{key}: expected {Text(expected)}, got {Text(actual)}");
            }
        }
    }

    private static void CheckRefusal(List<string> problems, string operation, string actor, Dictionary<string, object?> expectError, GoldenAnswer answer)
    {
        if (expectError.TryGetValue("status", out var status) && !string.Equals(Text(status), answer.Status.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal))
        {
            problems.Add($"refusal {operation} as {actor}: expected {Text(status)}, got {answer.Status}");
        }

        if (expectError.TryGetValue("code", out var code) && !string.Equals(Text(code), answer.ErrorCode, StringComparison.Ordinal))
        {
            problems.Add($"refusal {operation} as {actor}: expected code {Text(code)}, got {answer.ErrorCode}");
        }

        // The reason legacy refused for (tools/golden-extractor/reasons.json): ESTR's code is the reason or ends with ".<reason>".
        if (expectError.TryGetValue("reason", out var reason) && !ReasonMatches(Text(reason), answer.ErrorCode))
        {
            problems.Add($"refusal {operation} as {actor}: expected reason {Text(reason)}, got code {answer.ErrorCode ?? "none"}");
        }
    }

    private static bool ReasonMatches(string reason, string? code) =>
        code is not null && (string.Equals(code, reason, StringComparison.Ordinal) || code.EndsWith("." + reason, StringComparison.Ordinal));

    private IGoldenDriver Driver(string operation) => drivers.First(d => d.Operations.Contains(operation));

    private static Dictionary<string, object?> Resolve(Dictionary<string, object?> arguments, Dictionary<string, object?> saved) =>
        arguments.ToDictionary(kv => kv.Key, kv => ResolveValue(kv.Value, saved), StringComparer.Ordinal);

    /// <summary>A "$name" anywhere in the arguments (also inside lists and objects) is replaced by what the step that saved it answered.</summary>
    private static object? ResolveValue(object? value, Dictionary<string, object?> saved) => value switch
    {
        string s when s.StartsWith('$') && saved.TryGetValue(s[1..], out var v) => v,
        Dictionary<object, object> map => map.ToDictionary(kv => kv.Key, kv => ResolveValue(kv.Value, saved)),
        List<object> list => list.Select(x => ResolveValue(x, saved)).ToList(),
        _ => value,
    };

    private static bool SameBody(IReadOnlyDictionary<string, object?> a, IReadOnlyDictionary<string, object?> b) =>
        a.Count == b.Count && a.All(kv => b.TryGetValue(kv.Key, out var v) && string.Equals(Text(kv.Value), Text(v), StringComparison.Ordinal));

    /// <summary>
    /// Canonical text of an expected or answered value. A mapping (YAML object or a driver's dictionary) is written explicitly as
    /// {key=value,...} with keys in ordinal order, so two objects compare equal only when every field does, whatever their order.
    /// </summary>
    private static string Text(object? value) => value switch
    {
        null => "null",
        string s => s,
        System.Collections.IDictionary map => "{" + string.Join(",", map.Keys.Cast<object>()
            .Select(k => (Key: Text(k), Value: Text(map[k])))
            .OrderBy(e => e.Key, StringComparer.Ordinal)
            .Select(e => $"{e.Key}={e.Value}")) + "}",
        IReadOnlyDictionary<string, object?> map => "{" + string.Join(",", map.OrderBy(e => e.Key, StringComparer.Ordinal).Select(e => $"{e.Key}={Text(e.Value)}")) + "}",
        System.Collections.IEnumerable list => "[" + string.Join(",", list.Cast<object?>().Select(Text)) + "]",
        bool b => b ? "true" : "false",
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? "null",
    };
}
