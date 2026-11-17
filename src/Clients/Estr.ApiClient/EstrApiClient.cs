using System.Net.Http.Json;
using System.Text.Json;

namespace Estr.ApiClient;

public sealed record PingResult(Guid Id, string Message, string CreatedBy, string CreatedAt, long AuditSeq, bool Replayed);

/// <summary>An error the server answered with: stable code and an Arabic message that says what to do.</summary>
public sealed class EstrApiException(int status, string code, string message) : Exception(message)
{
    public int Status { get; } = status;

    public string Code { get; } = code;
}

/// <summary>
/// Talks to Estr.Api. The tenant is chosen by host name (target-architecture §5); when the client reaches the server by
/// another address (desktop on the same machine), <paramref name="tenantHost"/> is sent as the Host header.
/// </summary>
public sealed class EstrApiClient(HttpClient http, string? tenantHost = null)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<PingResult> CreatePingAsync(string message, string idempotencyKey, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "v1/diagnostics/pings")
        {
            Content = JsonContent.Create(new { message }, options: Json),
        };
        request.Headers.Add("Idempotency-Key", idempotencyKey);
        if (tenantHost is not null)
        {
            request.Headers.Host = tenantHost;
        }

        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw await ErrorAsync(response, cancellationToken).ConfigureAwait(false);
        }

        var body = await response.Content.ReadFromJsonAsync<PingBody>(Json, cancellationToken).ConfigureAwait(false)
            ?? throw new EstrApiException((int)response.StatusCode, "client.empty_response", "ردّ الخادم فارغ. أعد المحاولة.");
        var replayed = response.Headers.TryGetValues("Idempotent-Replayed", out var v) && v.Contains("true", StringComparer.Ordinal);
        return new PingResult(body.Id, body.Message, body.CreatedBy, body.CreatedAt, body.AuditSeq, replayed);
    }

    private static async Task<EstrApiException> ErrorAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            var problem = await response.Content.ReadFromJsonAsync<Problem>(Json, cancellationToken).ConfigureAwait(false);
            return new EstrApiException((int)response.StatusCode, problem?.Code ?? "http." + (int)response.StatusCode, problem?.Detail ?? problem?.Title ?? "تعذّر تنفيذ الطلب.");
        }
        catch (JsonException)
        {
            return new EstrApiException((int)response.StatusCode, "http." + (int)response.StatusCode, "تعذّر تنفيذ الطلب. أعد المحاولة أو تواصل مع مسؤول النظام.");
        }
    }

    private sealed record PingBody(Guid Id, string Message, string CreatedBy, string CreatedAt, long AuditSeq);

    private sealed record Problem(string? Title, string? Detail, string? Code);
}
