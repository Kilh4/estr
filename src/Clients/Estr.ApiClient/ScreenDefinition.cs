namespace Estr.ApiClient;

public sealed record ScreenText(string Ar);

public sealed record FieldChoice(string Value, ScreenText Label);

public sealed record ScreenField(string Name, string Type, ScreenText Label, string State, IReadOnlyList<FieldChoice>? Options);

public sealed record ScreenSection(string Section, ScreenText Title, IReadOnlyList<ScreenField> Fields);

public sealed record RuleCondition(string Field, IReadOnlyList<string> OneOf);

public sealed record FieldRule(RuleCondition When, string Target, string State);

public sealed record ScreenDefinition(string Id, int Version, ScreenText Title, IReadOnlyList<ScreenSection> Header,
    IReadOnlyList<FieldRule> FieldRules, IReadOnlyList<string> Actions);
