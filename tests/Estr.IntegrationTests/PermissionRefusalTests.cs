using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Estr.Testing;
using Estr.Web;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Estr.IntegrationTests;

public sealed class PermissionRefusalTests(DatabaseFixture fx)
{
    public static async Task<TheoryData<string, string, string>> ProtectedRoutesAsync()
    {
        var fixture = await TestContext.Current.GetFixture<DatabaseFixture>()
            ?? throw new InvalidOperationException("Endpoint enumeration requires the running API fixture.");
        var source = fixture.Api.Services.GetRequiredService<EndpointDataSource>();
        var cases = new TheoryData<string, string, string>();
        foreach (var (method, endpoint) in ApiRouteChecks.Methods(source))
        {
            if (endpoint.Metadata.GetMetadata<EstrAccessMetadata>() is { Access: EstrAccess.Permission } access)
            {
                var route = endpoint.RoutePattern.RawText ?? throw new InvalidOperationException("Missing route pattern.");
                // Any confirmed validation- or lookup-first findings belong here as explicit method/route exclusions.
                cases.Add(method, route, access.Permission ?? throw new InvalidOperationException($"Missing permission: {method} {route}"));
            }
        }

        return cases;
    }

    [Theory(DisableDiscoveryEnumeration = true)]
    [MemberData(nameof(ProtectedRoutesAsync))]
    public async Task FF30_a_browser_session_with_no_role_is_denied_before_binding_or_lookup(string method, string route, string permission)
    {
        var ct = TestContext.Current.CancellationToken;
        const string host = PostgresFixture.OtherHost;
        const string username = "permissionprobe";
        await fx.EnsureUserAsync(host, username, DatabaseFixture.TestPassword);
        using var browser = fx.Api.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true,
            BaseAddress = new Uri($"https://{host}/"),
        });
        using var signIn = await browser.PostAsJsonAsync("/v1/identity/sessions", new { username, password = DatabaseFixture.TestPassword, client = "browser" }, ct);
        Assert.Equal(HttpStatusCode.OK, signIn.StatusCode);
        var login = await signIn.Content.ReadFromJsonAsync<JsonElement>(ct);

        var current = await ApiCalls.SendAsync(browser, HttpMethod.Get, "/v1/access/me");
        Assert.Equal(HttpStatusCode.OK, current.Status);
        Assert.Empty(current.Body.GetProperty("assignments").EnumerateArray());
        Assert.Empty(current.Body.GetProperty("permissions").EnumerateArray());

        var path = Regex.Replace(route, @"\{[^{}]+\}", parameter =>
            parameter.Value.Contains(":guid", StringComparison.Ordinal) ? Guid.NewGuid().ToString("D") : "missing-code");
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (ApiRouteChecks.IsWrite(method))
        {
            request.Content = JsonContent.Create(new { });
            request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
            request.Headers.Add("X-CSRF-Token", login.GetProperty("csrfToken").GetString());
        }

        using var response = await browser.SendAsync(request, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == HttpStatusCode.Forbidden,
            $"{method} {route} ({permission}): expected 403 access.denied before binding or lookup, got {(int)response.StatusCode}. {body}");
        using var problem = JsonDocument.Parse(body);
        Assert.True(problem.RootElement.TryGetProperty("code", out var code) && code.GetString() == "access.denied",
            $"{method} {route} ({permission}): expected access.denied. {body}");
    }
}
