using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Estr.Persistence;
using Estr.Platform.Identity.Application;
using Estr.Testing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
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
    [InlineData("DELETE", "/v1/identity/sessions/current")] // unsafe and CSRF-enforced: 401 unknown, not 403 identity.csrf
    public async Task Device_session_in_a_cookie_receives_the_unknown_session_problem(string method, string path)
    {
        var session = await NewSessionAsync("device");
        using var http = Client(fx.Api);
        http.DefaultRequestHeaders.Add("Cookie", "estr_session=" + Guid.NewGuid().ToString("N"));
        var unknown = await RefusalCodeAsync(http, method, path);

        http.DefaultRequestHeaders.Remove("Cookie");
        http.DefaultRequestHeaders.Add("Cookie", "estr_session=" + session.Token);
        Assert.Equal(unknown, await RefusalCodeAsync(http, method, path));

        http.DefaultRequestHeaders.Remove("Cookie");
        http.DefaultRequestHeaders.Authorization = new("Bearer", session.Token);
        using var me = await http.GetAsync(Me, Ct);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode); // the refusal did not end the device session
    }

    /// <summary>
    /// Carbon's review of SEC-2 (F-2, F-3): the wrong transport must not reach the session's state at all. At 59 idle minutes it must not
    /// touch the session (which would move the idle window); at 61 it must not see "session.idle" nor revoke the session. Proof: the right
    /// transport afterwards still finds the session and ends it as idle (a touched session would be valid, a revoked one unknown).
    /// </summary>
    [Theory]
    [InlineData("browser")]
    [InlineData("device")]
    public async Task The_wrong_transport_neither_keeps_a_session_alive_nor_learns_or_ends_its_expiry(string kind)
    {
        var clock = new MutableTimeProvider(TimeProvider.System.GetUtcNow());
        await using var api = fx.Api.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(clock)));
        var session = await NewSessionAsync(kind, api.Services);
        using var http = Client(api);
        void Send(bool right, string token)
        {
            http.DefaultRequestHeaders.Authorization = null;
            http.DefaultRequestHeaders.Remove("Cookie");
            if ((kind == "browser") == right)
            {
                http.DefaultRequestHeaders.Add("Cookie", "estr_session=" + token);
            }
            else
            {
                http.DefaultRequestHeaders.Authorization = new("Bearer", token);
            }
        }

        Send(right: false, Guid.NewGuid().ToString("N"));
        var unknown = await RefusalCodeAsync(http, "GET", Me);

        clock.Advance(TimeSpan.FromMinutes(59));
        Send(right: false, session.Token);
        Assert.Equal(unknown, await RefusalCodeAsync(http, "GET", Me));

        clock.Advance(TimeSpan.FromMinutes(2)); // 61 minutes since sign-in, the only activity
        Assert.Equal(unknown, await RefusalCodeAsync(http, "GET", Me));

        Send(right: true, session.Token);
        Assert.Equal("session.idle", await RefusalCodeAsync(http, "GET", Me));
    }

    [Theory]
    [InlineData("Production", "http", true)]
    [InlineData("Testing", "http", true)]      // any environment but Development, not only Production
    [InlineData("Development", "http", false)]
    [InlineData("Development", "https", true)]
    public async Task Sign_in_sets_the_browser_cookie_for_the_host_environment(string environment, string scheme, bool secure)
    {
        await using var api = fx.Api.WithWebHostBuilder(b => b.UseEnvironment(environment));
        using var http = Client(api, scheme);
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

    private static HttpClient Client(WebApplicationFactory<Program> api, string scheme = "http") =>
        api.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri($"{scheme}://{Host}/"),
            HandleCookies = false,
            AllowAutoRedirect = false,
        });

    private async Task<string> NewUserAsync()
    {
        var username = "u" + Guid.NewGuid().ToString("N")[..10] + "x";
        await fx.EnsureUserAsync(Host, username, DatabaseFixture.TestPassword);
        return username;
    }

    private async Task<SignedIn> NewSessionAsync(string kind, IServiceProvider? services = null)
    {
        var username = await NewUserAsync();
        services ??= fx.Api.Services;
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
