using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using Estr.ApiClient;

namespace Estr.Desktop.ScreenEngine;

public sealed record FormSection(string Title, IReadOnlyList<FormField> Fields);

public sealed partial class FormField(ScreenField definition, Action valueChanged) : ObservableObject
{
    public ScreenField Definition { get; } = definition;

    [ObservableProperty]
    private string? value;

    [ObservableProperty]
    private string state = definition.State;

    [ObservableProperty]
    private string error = string.Empty;

    partial void OnValueChanged(string? value) => valueChanged();
}

/// <summary>A record being edited. Field order and labels come from the server, and the last matching rule sets the state.</summary>
public sealed class ScreenForm
{
    private readonly IReadOnlyList<FieldRule> rules;
    private readonly Dictionary<string, FormField> fields = new(StringComparer.Ordinal);
    private Dictionary<string, string>? previousValues;
    private string requestKey = string.Empty;

    public ScreenForm(ScreenDefinition definition)
    {
        if (definition.Version != 1 || definition.Title?.Ar is not { Length: > 0 } ||
            definition.Header is not { Count: > 0 } || definition.FieldRules is null ||
            definition.Actions is null || !definition.Actions.Contains("submit", StringComparer.Ordinal))
        {
            throw InvalidDefinition();
        }

        Title = definition.Title.Ar;
        rules = definition.FieldRules;
        var sections = new List<FormSection>();
        foreach (var section in definition.Header)
        {
            if (section?.Title?.Ar is not { Length: > 0 } || section.Fields is not { Count: > 0 })
            {
                throw InvalidDefinition();
            }

            var sectionFields = new List<FormField>();
            foreach (var field in section.Fields)
            {
                if (field?.Label?.Ar is not { Length: > 0 } || string.IsNullOrWhiteSpace(field.Name) ||
                    field.Name == "step" || !IsState(field.State) ||
                    field.Type is not ("select" or "textarea" or "money" or "text" or "code") ||
                    (field.Type == "select" && (field.Options is not { Count: > 0 } ||
                        field.Options.Any(o => o?.Label?.Ar is not { Length: > 0 } || string.IsNullOrEmpty(o.Value)))))
                {
                    throw InvalidDefinition();
                }

                var editor = new FormField(field, RefreshStates);
                if (!fields.TryAdd(field.Name, editor))
                {
                    throw InvalidDefinition();
                }

                sectionFields.Add(editor);
            }

            sections.Add(new FormSection(section.Title.Ar, sectionFields));
        }

        foreach (var rule in rules)
        {
            if (rule?.When?.OneOf is not { Count: > 0 } || rule.When.Field is null || !fields.ContainsKey(rule.When.Field) ||
                rule.Target is null || !fields.ContainsKey(rule.Target) || !IsState(rule.State))
            {
                throw InvalidDefinition();
            }
        }

        Sections = sections;
        RefreshStates();
    }

    public string Title { get; }

    public IReadOnlyList<FormSection> Sections { get; }

    private static bool IsState(string state) => state is "input" or "required" or "display" or "hidden" or "highlight";

    private static JsonException InvalidDefinition() => new("Unsupported screen definition.");

    private void RefreshStates()
    {
        foreach (var field in fields.Values)
        {
            var state = field.Definition.State;
            foreach (var rule in rules)
            {
                if (rule.Target == field.Definition.Name && fields[rule.When.Field].Value is { } source &&
                    rule.When.OneOf.Contains(source, StringComparer.Ordinal))
                {
                    state = rule.State;
                }
            }

            field.State = state;
            field.Error = string.Empty;
        }
    }

    /// <summary>Reuse the key on a retry of the same body; the owner scopes this form to one request and step.</summary>
    public bool TrySubmit([NotNullWhen(true)] out IReadOnlyDictionary<string, string>? values, out string idempotencyKey)
    {
        var body = new Dictionary<string, string>(StringComparer.Ordinal);
        var valid = true;
        foreach (var field in fields.Values)
        {
            field.Error = string.Empty;
            if (field.State is "hidden" or "display")
            {
                continue;
            }

            if (field.State == "required" && string.IsNullOrWhiteSpace(field.Value))
            {
                field.Error = $"أدخل قيمة «{field.Definition.Label.Ar}».";
                valid = false;
            }
            else if (field.Value is { Length: > 0 } value)
            {
                body.Add(field.Definition.Name, value);
            }
        }

        if (!valid)
        {
            values = null;
            idempotencyKey = string.Empty;
            return false;
        }

        if (previousValues is null || previousValues.Count != body.Count ||
            body.Any(p => !previousValues.TryGetValue(p.Key, out var prior) || prior != p.Value))
        {
            requestKey = Guid.NewGuid().ToString();
            previousValues = body;
        }

        values = body;
        idempotencyKey = requestKey;
        return true;
    }
}
