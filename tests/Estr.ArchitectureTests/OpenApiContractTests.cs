using System.Text.Json;

namespace Estr.ArchitectureTests;

public sealed class OpenApiContractTests
{
    private static readonly HashSet<string> HttpMethods = new(StringComparer.Ordinal)
    {
        "get", "put", "post", "delete", "options", "head", "patch", "trace",
    };

    [Fact]
    public void FF22_operations_declare_their_names_success_schemas_and_authentication_failures()
    {
        var contract = Path.Combine(EstrAssemblies.RepoRoot, "contracts", "openapi", "estr-v1.json");
        using var document = JsonDocument.Parse(File.ReadAllText(contract));
        var violations = new List<string>();

        foreach (var path in document.RootElement.GetProperty("paths").EnumerateObject())
        {
            foreach (var operation in path.Value.EnumerateObject().Where(property => HttpMethods.Contains(property.Name)))
            {
                CheckOperation(path.Name, operation, violations);
            }
        }

        Assert.Empty(violations);
    }

    private static void CheckOperation(string path, JsonProperty operation, List<string> violations)
    {
        var name = $"{operation.Name.ToUpperInvariant()} {path}";
        if (operation.Value.TryGetProperty("operationId", out var id)
            && id.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(id.GetString()))
        {
            name += $" ({id.GetString()})";
        }
        else
        {
            violations.Add($"{name} has no operationId.");
        }

        var responses = operation.Value.GetProperty("responses");
        var success = responses.EnumerateObject().Where(response => response.Name.Length == 3 && response.Name[0] == '2').ToArray();
        if (success.Length == 0)
        {
            violations.Add($"{name} has no success response.");
        }

        foreach (var response in success.Where(response => response.Name != "204"))
        {
            if (!response.Value.TryGetProperty("content", out var content)
                || !content.TryGetProperty("application/json", out var json)
                || !json.TryGetProperty("schema", out var schema)
                || schema.ValueKind is not (JsonValueKind.Object or JsonValueKind.True or JsonValueKind.False))
            {
                violations.Add($"{name} response {response.Name} has no JSON schema.");
            }
        }

        var anonymous = path.StartsWith("/health/", StringComparison.Ordinal)
            || path.StartsWith("/openapi/", StringComparison.Ordinal)
            || (path == "/v1/identity/sessions" && operation.Name == "post");
        if (!anonymous && !responses.TryGetProperty("401", out _))
        {
            violations.Add($"{name} has no 401 response.");
        }
    }
}
