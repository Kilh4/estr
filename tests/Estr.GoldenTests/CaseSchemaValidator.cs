using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using YamlDotNet.RepresentationModel;

namespace Estr.GoldenTests;

/// <summary>
/// Validates a golden case file against golden/schema/case.schema.json (JSON Schema 2020-12) with no new dependency: the subset of
/// keywords the schema uses is implemented here, and a keyword this class does not know fails loudly instead of being skipped.
/// YAML scalars are typed by the YAML 1.2 core schema (plain true/false/null/integers/decimals; anything quoted is a string), so
/// "integer" and "string" in the schema mean the same thing they mean to tools/reference-calcs/verify_cases.py.
/// </summary>
public sealed partial class CaseSchemaValidator
{
    private static readonly HashSet<string> Annotations = ["$schema", "$id", "title", "description", "default", "format", "$defs"];
    private readonly JsonElement root;

    public CaseSchemaValidator(string schemaJson)
    {
        root = JsonDocument.Parse(schemaJson).RootElement.Clone();
    }

    public IReadOnlyList<string> Validate(string yaml)
    {
        var stream = new YamlStream();
        stream.Load(new StringReader(yaml));
        var errors = new List<string>();
        Check(root, ToJson(stream.Documents[0].RootNode), "", errors);
        return errors;
    }

    private static JsonNode? ToJson(YamlNode node) => node switch
    {
        YamlMappingNode map => new JsonObject(map.Children.Select(kv => KeyValuePair.Create(((YamlScalarNode)kv.Key).Value ?? string.Empty, ToJson(kv.Value)))),
        YamlSequenceNode seq => new JsonArray(seq.Children.Select(ToJson).ToArray()),
        YamlScalarNode s => Scalar(s),
        _ => throw new InvalidOperationException($"unsupported YAML node {node.NodeType}"),
    };

    private static JsonValue? Scalar(YamlScalarNode s)
    {
        var text = s.Value ?? string.Empty;
        if (s.Style is not YamlDotNet.Core.ScalarStyle.Plain)
        {
            return JsonValue.Create(text);
        }

        return text switch
        {
            "" or "~" or "null" or "Null" or "NULL" => null,
            "true" or "True" or "TRUE" => JsonValue.Create(true),
            "false" or "False" or "FALSE" => JsonValue.Create(false),
            _ when IntegerText().IsMatch(text) => JsonValue.Create(long.Parse(text, CultureInfo.InvariantCulture)),
            _ when DecimalText().IsMatch(text) => JsonValue.Create(decimal.Parse(text, CultureInfo.InvariantCulture)),
            _ => JsonValue.Create(text),
        };
    }

    private void Check(JsonElement schema, JsonNode? value, string at, List<string> errors)
    {
        if (schema.ValueKind == JsonValueKind.True)
        {
            return;
        }

        if (schema.ValueKind == JsonValueKind.False)
        {
            errors.Add($"{at}: not allowed");
            return;
        }

        foreach (var keyword in schema.EnumerateObject())
        {
            CheckKeyword(schema, keyword, value, at, errors);
        }
    }

    private void CheckKeyword(JsonElement schema, JsonProperty keyword, JsonNode? value, string at, List<string> errors)
    {
        var k = keyword.Value;
        switch (keyword.Name)
        {
            case var a when Annotations.Contains(a):
                return;
            case "$ref":
                Check(Resolve(k.GetString()!), value, at, errors);
                return;
            case "type":
                CheckType(k, value, at, errors);
                return;
            case "enum":
                if (!k.EnumerateArray().Any(e => SameValue(e, value)))
                {
                    errors.Add($"{at}: {Show(value)} is not one of {k.GetRawText()}");
                }

                return;
            case "const":
                if (!SameValue(k, value))
                {
                    errors.Add($"{at}: {Show(value)} is not {k.GetRawText()}");
                }

                return;
            case "pattern":
                if (value is JsonValue v && v.TryGetValue<string>(out var text) && !Regex.IsMatch(text, k.GetString()!, RegexOptions.None, TimeSpan.FromSeconds(1)))
                {
                    errors.Add($"{at}: {Show(value)} does not match {k.GetString()}");
                }

                return;
            case "minimum":
                if (value is JsonValue n && n.TryGetValue<long>(out var number) && number < k.GetDecimal())
                {
                    errors.Add($"{at}: {number} is below {k.GetDecimal()}");
                }

                return;
            case "minItems":
                if (value is JsonArray arr && arr.Count < k.GetInt32())
                {
                    errors.Add($"{at}: {arr.Count} items, at least {k.GetInt32()} required");
                }

                return;
            case "required":
                CheckRequired(k, value, at, errors);
                return;
            case "properties":
            case "additionalProperties":
                if (keyword.Name == "properties" || !schema.TryGetProperty("properties", out _))
                {
                    CheckProperties(schema, value, at, errors);
                }

                return;
            case "items":
                if (value is JsonArray items)
                {
                    for (var i = 0; i < items.Count; i++)
                    {
                        Check(k, items[i], $"{at}/{i}", errors);
                    }
                }

                return;
            case "contains":
                if (value is JsonArray list && !list.Any(x => Passes(k, x)))
                {
                    errors.Add($"{at}: no item matches the contains schema");
                }

                return;
            default:
                CheckApplicator(schema, keyword, value, at, errors);
                return;
        }
    }

    private void CheckApplicator(JsonElement schema, JsonProperty keyword, JsonNode? value, string at, List<string> errors)
    {
        var k = keyword.Value;
        switch (keyword.Name)
        {
            case "allOf":
                foreach (var s in k.EnumerateArray())
                {
                    Check(s, value, at, errors);
                }

                return;
            case "anyOf":
                if (!k.EnumerateArray().Any(s => Passes(s, value)))
                {
                    errors.Add($"{at}: {Show(value)} is not valid under any of the given schemas");
                }

                return;
            case "oneOf":
                var count = k.EnumerateArray().Count(s => Passes(s, value));
                if (count != 1)
                {
                    errors.Add($"{at}: valid under {count} of the oneOf schemas, exactly one required");
                }

                return;
            case "if":
                var branch = Passes(k, value) ? "then" : "else";
                if (schema.TryGetProperty(branch, out var next))
                {
                    Check(next, value, at, errors);
                }

                return;
            case "then":
            case "else":
                return; // applied by "if"
            default:
                throw new NotSupportedException($"case.schema.json uses the keyword \"{keyword.Name}\" at {at}, which CaseSchemaValidator does not implement");
        }
    }

    private void CheckProperties(JsonElement schema, JsonNode? value, string at, List<string> errors)
    {
        if (value is not JsonObject obj)
        {
            return;
        }

        var declared = schema.TryGetProperty("properties", out var props) ? props : default;
        foreach (var (name, child) in obj)
        {
            if (declared.ValueKind == JsonValueKind.Object && declared.TryGetProperty(name, out var sub))
            {
                Check(sub, child, $"{at}/{name}", errors);
            }
            else if (schema.TryGetProperty("additionalProperties", out var extra))
            {
                if (extra.ValueKind == JsonValueKind.False)
                {
                    errors.Add($"{at}: additional property '{name}' is not allowed");
                }
                else
                {
                    Check(extra, child, $"{at}/{name}", errors);
                }
            }
        }
    }

    private static void CheckRequired(JsonElement required, JsonNode? value, string at, List<string> errors)
    {
        if (value is not JsonObject obj)
        {
            return;
        }

        foreach (var name in required.EnumerateArray().Select(n => n.GetString()!).Where(n => !obj.ContainsKey(n)))
        {
            errors.Add($"{at}: '{name}' is required");
        }
    }

    private static void CheckType(JsonElement type, JsonNode? value, string at, List<string> errors)
    {
        var wanted = type.ValueKind == JsonValueKind.Array ? type.EnumerateArray().Select(t => t.GetString()!).ToList() : [type.GetString()!];
        if (!wanted.Any(t => IsType(t, value)))
        {
            errors.Add($"{at}: {Show(value)} is not of type {string.Join("|", wanted)}");
        }
    }

    private static bool IsType(string type, JsonNode? value) => type switch
    {
        "null" => value is null,
        "object" => value is JsonObject,
        "array" => value is JsonArray,
        "string" => value is JsonValue v && v.GetValueKind() == JsonValueKind.String,
        "boolean" => value is JsonValue b && b.GetValueKind() is JsonValueKind.True or JsonValueKind.False,
        "integer" => value is JsonValue i && i.TryGetValue<long>(out _),
        "number" => value is JsonValue n && n.GetValueKind() == JsonValueKind.Number,
        _ => throw new NotSupportedException($"JSON Schema type {type}"),
    };

    private bool Passes(JsonElement schema, JsonNode? value)
    {
        var errors = new List<string>();
        Check(schema, value, "", errors);
        return errors.Count == 0;
    }

    private JsonElement Resolve(string reference)
    {
        if (!reference.StartsWith("#/", StringComparison.Ordinal))
        {
            throw new NotSupportedException($"$ref {reference}: only local references are supported");
        }

        var node = root;
        foreach (var part in reference[2..].Split('/'))
        {
            node = node.GetProperty(part);
        }

        return node;
    }

    private static bool SameValue(JsonElement expected, JsonNode? value) =>
        expected.ValueKind == JsonValueKind.Null ? value is null : value is not null && JsonNode.DeepEquals(JsonNode.Parse(expected.GetRawText()), value);

    private static string Show(JsonNode? value) => value?.ToJsonString() ?? "null";

    [GeneratedRegex(@"^-?(0|[1-9][0-9]*)$")]
    private static partial Regex IntegerText();

    [GeneratedRegex(@"^-?(0|[1-9][0-9]*)\.[0-9]+$")]
    private static partial Regex DecimalText();
}
