using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Estr.Persistence;

namespace Estr.IntegrationTests;

/// <summary>A response as the tests read it: status, JSON body, and whether the server replayed an earlier answer.</summary>
public sealed record ApiAnswer(HttpStatusCode Status, JsonElement Body, bool Replayed)
{
    public string? Code => Body.ValueKind == JsonValueKind.Object && Body.TryGetProperty("code", out var c) ? c.GetString() : null;

    public Guid Id => Body.GetProperty("id").GetGuid();
}

public static class ApiCalls
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Sends JSON; every non-GET request gets an Idempotency-Key (a new one unless given).</summary>
    public static async Task<ApiAnswer> SendAsync(HttpClient http, HttpMethod method, string path, object? body = null, string? key = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        if (method != HttpMethod.Get)
        {
            request.Headers.Add("Idempotency-Key", key ?? Guid.NewGuid().ToString());
        }

        using var response = await http.SendAsync(request, Ct);
        var text = await response.Content.ReadAsStringAsync(Ct);
        var json = text.Length == 0 ? default : JsonSerializer.Deserialize<JsonElement>(text);
        return new ApiAnswer(response.StatusCode, json, response.Headers.Contains("Idempotent-Replayed"));
    }

    /// <summary>A tenant of the test's own (the head office is created by migration 0003).</summary>
    public static async Task<TenantInfo> NewTenantAsync(DatabaseFixture fx, string prefix)
    {
        var code = prefix + Guid.NewGuid().ToString("N")[..10];
        return await fx.Pg.Migrator.CreateTenantAsync(code, $"{code}.estr.test", "منشأة اختبار " + code, fx.Pg.AppRole, TextWriter.Null, Ct);
    }

    public static string Host(TenantInfo t) => $"{t.Code}.estr.test";
}
