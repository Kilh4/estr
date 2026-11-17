namespace Estr.Kernel;

/// <summary>
/// A number the system computes for a decision, with what it was computed from (constitution 18).
/// <see cref="Inputs"/> holds text forms so money keeps its decimals.
/// </summary>
public sealed record ExplainedResult<T>(
    T Value,
    IReadOnlyDictionary<string, string> Inputs,
    string Formula,
    string Source,
    string RuleVersion);
