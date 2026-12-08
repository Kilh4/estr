using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Estr.Persistence;
using Estr.Platform.Identity.Application;
using Estr.Testing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Net.Http.Headers;

namespace Estr.IntegrationTests;

public sealed class SessionTransportTests(DatabaseFixture fx)
{
    private const string Host = PostgresFixture.ShabeelHost;
    private const string Me = "/v1/identity/me";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("GET", Me)]
    [InlineData("DELETE", "/v1/identity/sessions/current")]
    public async Task Browser_session_requires_its_cookie_and_survives_refusal(string method, string path)
    {
        var session = await NewSessionAsync("browser");
        using var http = Client(fx.Api);
        http.DefaultRequestHeaders.Authorization = new("Bearer", Guid.NewGuid().ToString("N"));
        var unknown = await RefusalCodeAsync(http, method, path);

        http.DefaultRequestHeaders.Authorization = new("Bearer", session.Token);
        Assert.Equal(unknown, await RefusalCodeAsync(http, method, path));

        http.DefaultRequestHeaders.Authorization = null;
        http.DefaultRequestHeaders.Add("Cookie", "estr_session=" + session.Token);
        using var me = await http.GetAsync(Me, Ct);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        var body = await me.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(session.SessionId, body.GetProperty("sessionId").GetGuid());
    }

    [Theory]
    [InlineData("GET", Me)]
    [InlineData("POST", "/v1/identity/sessions/current/csrf")]
    public async Task Device_session_in_a_cookie_receives_the_unknown_session_problem(string method, string path)
    {
        var session = await NewSessionAsync("device");
        using var http = Client(fx.Api);
        http.DefaultRequestHeaders.Add("Cookie", "estr_session=" + Guid.NewGuid().ToString("N"));
        var unknown = await RefusalCodeAsync(http, method, path);

        http.DefaultRequestHeaders.Remove("Cookie");
        http.DefaultRequestHeaders.Add("Cookie", "estr_session=" + session.Token);
        Assert.Equal(unknown, await RefusalCodeAsync(http, method, path));
    }

    [Theory]
    [InlineData("Production", true)]
    [InlineData("Development", false)]
    public async Task Http_sign_in_sets_the_browser_cookie_for_the_host_environment(string environment, bool secure)
    {
        await using var api = fx.Api.WithWebHostBuilder(b => b.UseEnvironment(environment));
        using var http = Client(api);
        var username = await NewUserAsync();
        using var response = await http.PostAsJsonAsync("/v1/identity/sessions",
            new LoginRequest(username, DatabaseFixture.TestPassword, "browser"), Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var cookie = SetCookieHeaderValue.Parse(Assert.Single(response.Headers.GetValues("Set-Cookie")));
        Assert.Equal("estr_session", cookie.Name.Value);
        Assert.True(cookie.HttpOnly);
        Assert.Equal(SameSiteMode.Strict, cookie.SameSite);
        Assert.Equal("/", cookie.Path.Value);
        Assert.Equal(secure, cookie.Secure);
    }

    private static HttpClient Client(WebApplicationFactory<Program> api) =>
        api.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri($"http://{Host}/"),
            HandleCookies = false,
            AllowAutoRedirect = false,
        });

    private async Task<string> NewUserAsync()
    {
        var username = "u" + Guid.NewGuid().ToString("N")[..10] + "x";
        await fx.EnsureUserAsync(Host, username, DatabaseFixture.TestPassword);
        return username;
    }

    private async Task<SignedIn> NewSessionAsync(string kind)
    {
        var username = await NewUserAsync();
        var services = fx.Api.Services;
        var tenant = await services.GetRequiredService<TenantDirectory>().FindByHostAsync(Host, Ct);
        Assert.NotNull(tenant);
        var outcome = await services.GetRequiredService<LoginHandler>().HandleAsync(tenant.Id,
            new LoginRequest(username, DatabaseFixture.TestPassword, kind), null, null, "transport-test", Ct);
        return Assert.IsType<LoginOutcome.Success>(outcome).Session;
    }

    private static async Task<string> RefusalCodeAsync(HttpClient http, string method, string path)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        using var response = await http.SendAsync(request, Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        return Assert.IsType<string>(problem.GetProperty("code").GetString());
    }
}
