using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Estr.ApiClient;
using Estr.Testing;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Estr.IntegrationTests;

/// <summary>
/// Slice 8, identity and sessions: BR-SEC02, BR-SEC03, BR-SEC05, BR-SEC06, BR-SEC10. Each test runs its own API host with a clock
/// it moves (idle and lock expiry), on the shared database, with users of its own. Expected values marked "recorded" come from
/// ESTR 5.0's own test run (tools/golden-extractor, security10, 2026-11-17).
/// </summary>
public sealed class IdentityTests(DatabaseFixture fx)
{
    private const string Host = PostgresFixture.ShabeelHost;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class Env : IAsyncDisposable
    {
        public required WebApplicationFactory<Program> Api { get; init; }

        public required MutableTimeProvider Clock { get; init; }

        // HTTPS like production: the session cookie is Secure outside Development (SEC-2), so a cookie jar sends it back over HTTPS only.
        public HttpClient Http(string host = Host) =>
            Api.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri($"https://{host}/"), HandleCookies = true });

        public ValueTask DisposeAsync() => Api.DisposeAsync();
    }

    private Env Start()
    {
        var clock = new MutableTimeProvider(TimeProvider.System.GetUtcNow());
        var api = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            DatabaseFixture.ConfigureHermetic(b, fx.Pg.AppConnectionString);
            b.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(clock));
        });
        return new Env { Api = api, Clock = clock };
    }

    private async Task<string> NewUserAsync(Env env, string password = DatabaseFixture.TestPassword)
    {
        var name = "u" + Guid.NewGuid().ToString("N")[..10] + "x"; // ends in a letter: the user-name rule strips trailing digits
        await fx.EnsureUserAsync(Host, name, password, env.Api.Services);
        return name;
    }

    private static Task<HttpResponseMessage> LoginAsync(HttpClient http, string username, string password, string? client = null) =>
        http.PostAsJsonAsync("v1/identity/sessions", new { username, password, client }, Ct);

    private static async Task<string?> CodeAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString();

    private static async Task<HttpClient> DeviceAsync(Env env, string username, string host = Host)
    {
        var http = env.Http(host);
        var body = await (await LoginAsync(http, username, DatabaseFixture.TestPassword, "device")).Content.ReadFromJsonAsync<JsonElement>(Ct);
        http.DefaultRequestHeaders.Authorization = new("Bearer", body.GetProperty("deviceToken").GetString());
        return http;
    }

    [Fact]
    public async Task Browser_sign_in_sets_an_httponly_cookie_and_unsafe_requests_need_the_csrf_token()
    {
        await using var env = Start();
        var user = await NewUserAsync(env);
        using var http = env.Http();
        var login = await LoginAsync(http, user, DatabaseFixture.TestPassword);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var cookie = Assert.Single(login.Headers.GetValues("Set-Cookie"));
        Assert.Contains("estr_session=", cookie, StringComparison.Ordinal);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        var body = await login.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(JsonValueKind.Null, body.GetProperty("deviceToken").ValueKind);
        var csrf = body.GetProperty("csrfToken").GetString();

        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("v1/identity/me", Ct)).StatusCode);

        using var noCsrf = new HttpRequestMessage(HttpMethod.Post, "v1/diagnostics/pings") { Content = JsonContent.Create(new { message = "بلا رمز" }) };
        noCsrf.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var refused = await http.SendAsync(noCsrf, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Equal("identity.csrf", await CodeAsync(refused));

        using var withCsrf = new HttpRequestMessage(HttpMethod.Post, "v1/diagnostics/pings") { Content = JsonContent.Create(new { message = "برمز" }) };
        withCsrf.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        withCsrf.Headers.Add("X-CSRF-Token", csrf);
        Assert.Equal(HttpStatusCode.Created, (await http.SendAsync(withCsrf, Ct)).StatusCode);
    }

    /// <summary>
    /// The browser keeps {sessionId, csrfToken} in sessionStorage (web/src/api-client.ts, P0-4). Neither value, alone or together,
    /// may open the session: only the HttpOnly cookie's token does, and it is a different value from both.
    /// </summary>
    [Fact]
    public async Task What_the_browser_keeps_in_session_storage_cannot_open_the_session_without_the_httponly_cookie()
    {
        await using var env = Start();
        var user = await NewUserAsync(env);
        using var http = env.Http();
        var login = await LoginAsync(http, user, DatabaseFixture.TestPassword);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var body = await login.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var sessionId = body.GetProperty("sessionId").GetString()!;
        var csrf = body.GetProperty("csrfToken").GetString()!;
        var setCookie = Assert.Single(login.Headers.GetValues("Set-Cookie"));
        var token = setCookie.Split(';')[0]["estr_session=".Length..];

        Assert.NotEqual(sessionId, token);
        Assert.NotEqual(csrf, token);
        Assert.NotEqual(sessionId, csrf);

        using var bare = env.Api.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri($"http://{Host}/"), HandleCookies = false });

        async Task<HttpStatusCode> MeWith(Action<HttpRequestMessage> credential)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "v1/identity/me");
            credential(request);
            return (await bare.SendAsync(request, Ct)).StatusCode;
        }

        Assert.Equal(HttpStatusCode.Unauthorized, await MeWith(r => r.Headers.Add("Cookie", "estr_session=" + sessionId)));
        Assert.Equal(HttpStatusCode.Unauthorized, await MeWith(r => r.Headers.Add("Cookie", "estr_session=" + csrf)));
        Assert.Equal(HttpStatusCode.Unauthorized, await MeWith(r => r.Headers.Authorization = new("Bearer", sessionId)));
        Assert.Equal(HttpStatusCode.Unauthorized, await MeWith(r => r.Headers.Authorization = new("Bearer", csrf)));
        Assert.Equal(HttpStatusCode.Unauthorized, await MeWith(r => r.Headers.Add("X-CSRF-Token", csrf)));

        using var write = new HttpRequestMessage(HttpMethod.Post, "v1/diagnostics/pings") { Content = JsonContent.Create(new { message = "بالمعرّف والرمز فقط" }) };
        write.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        write.Headers.Add("Cookie", "estr_session=" + sessionId);
        write.Headers.Add("X-CSRF-Token", csrf);
        Assert.Equal(HttpStatusCode.Unauthorized, (await bare.SendAsync(write, Ct)).StatusCode);

        // Control: the cookie's own token opens it, so the refusals above are about the value, not the request shape.
        Assert.Equal(HttpStatusCode.OK, await MeWith(r => r.Headers.Add("Cookie", "estr_session=" + token)));
    }

    /// <summary>
    /// SEC-1: a tab opened on its own shares the cookie but has no CSRF token. It renews the token with the cookie alone; the old token
    /// stops working and the new one works. Device sessions, anonymous callers and ended sessions get nothing.
    /// </summary>
    [Fact]
    public async Task A_cookie_session_renews_its_csrf_token_and_only_the_new_token_works()
    {
        await using var env = Start();
        var user = await NewUserAsync(env);
        using var http = env.Http();
        var login = await (await LoginAsync(http, user, DatabaseFixture.TestPassword)).Content.ReadFromJsonAsync<JsonElement>(Ct);
        var oldCsrf = login.GetProperty("csrfToken").GetString()!;
        var sessionId = login.GetProperty("sessionId").GetString()!;

        var renewed = await http.PostAsync("v1/identity/sessions/current/csrf", null, Ct);   // the cookie, and no CSRF header
        Assert.Equal(HttpStatusCode.OK, renewed.StatusCode);
        var body = await renewed.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(sessionId, body.GetProperty("sessionId").GetString());
        var newCsrf = body.GetProperty("csrfToken").GetString()!;
        Assert.NotEqual(oldCsrf, newCsrf);

        async Task<HttpResponseMessage> PingWith(string csrf)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "v1/diagnostics/pings") { Content = JsonContent.Create(new { message = "بعد التجديد" }) };
            request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
            request.Headers.Add("X-CSRF-Token", csrf);
            return await http.SendAsync(request, Ct);
        }

        var stale = await PingWith(oldCsrf);
        Assert.Equal(HttpStatusCode.Forbidden, stale.StatusCode);
        Assert.Equal("identity.csrf", await CodeAsync(stale));
        Assert.Equal(HttpStatusCode.Created, (await PingWith(newCsrf)).StatusCode);

        // Only the renewal endpoint is exempt: every other unsafe cookie request still needs the token.
        using var noToken = new HttpRequestMessage(HttpMethod.Post, "v1/identity/sessions:sign-out-others");
        Assert.Equal(HttpStatusCode.Forbidden, (await http.SendAsync(noToken, Ct)).StatusCode);

        // A device session has no CSRF token to renew.
        using var device = await DeviceAsync(env, user);
        var refused = await device.PostAsync("v1/identity/sessions/current/csrf", null, Ct);
        Assert.Equal("identity.csrf_not_browser", await CodeAsync(refused));

        // No session, or an ended one: nothing.
        using var anonymous = env.Http();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync("v1/identity/sessions/current/csrf", null, Ct)).StatusCode);
        using var logout = new HttpRequestMessage(HttpMethod.Delete, "v1/identity/sessions/current");
        logout.Headers.Add("X-CSRF-Token", newCsrf);
        Assert.Equal(HttpStatusCode.NoContent, (await http.SendAsync(logout, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.PostAsync("v1/identity/sessions/current/csrf", null, Ct)).StatusCode);
    }

    /// <summary>
    /// TD-057: a browser that still holds a live cookie session (its tab lost the token: a sign-out the server never heard) signs in
    /// as someone else. The new cookie replaces the old one, and the old session ends on the server in the same sign-in, instead of
    /// living on until the idle limit. A wrong password ends nothing (WEB-1, N-1).
    /// </summary>
    [Fact]
    public async Task Signing_in_over_a_live_browser_session_ends_that_session_on_the_server()
    {
        await using var env = Start();
        var first = await NewUserAsync(env);
        var second = await NewUserAsync(env);
        using var http = env.Http();
        var firstToken = Assert.Single((await LoginAsync(http, first, DatabaseFixture.TestPassword)).Headers.GetValues("Set-Cookie")).Split(';')[0]["estr_session=".Length..];

        async Task<HttpResponseMessage> SignInWithRenewedToken(string username, string password)
        {
            var csrf = (await (await http.PostAsync("v1/identity/sessions/current/csrf", null, Ct)).Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("csrfToken").GetString();
            using var request = new HttpRequestMessage(HttpMethod.Post, "v1/identity/sessions") { Content = JsonContent.Create(new { username, password }) };
            request.Headers.Add("X-CSRF-Token", csrf);
            return await http.SendAsync(request, Ct);
        }

        using var bare = env.Api.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri($"https://{Host}/"), HandleCookies = false });
        async Task<HttpStatusCode> MeWithFirstCookie()
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "v1/identity/me");
            request.Headers.Add("Cookie", "estr_session=" + firstToken);
            return (await bare.SendAsync(request, Ct)).StatusCode;
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await SignInWithRenewedToken(second, "wrong-password-xx")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, await MeWithFirstCookie());

        Assert.Equal(HttpStatusCode.OK, (await SignInWithRenewedToken(second, DatabaseFixture.TestPassword)).StatusCode);
        Assert.Equal(second, (await (await http.GetAsync("v1/identity/me", Ct)).Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("username").GetString());
        Assert.Equal(HttpStatusCode.Unauthorized, await MeWithFirstCookie());
    }

    [Fact]
    public async Task Five_failures_lock_the_name_for_15_minutes_even_with_the_right_password()
    {
        await using var env = Start();
        var user = await NewUserAsync(env);
        using var http = env.Http();
        for (var i = 0; i < 5; i++)
        {
            var wrong = await LoginAsync(http, user, "wrong-password-xx");
            Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode); // recorded: 401 ×5
            Assert.Equal("identity.invalid_credentials", await CodeAsync(wrong));
        }

        var locked = await LoginAsync(http, user, DatabaseFixture.TestPassword);
        Assert.Equal(HttpStatusCode.Locked, locked.StatusCode); // recorded: 423, minutes 15
        Assert.Equal(15, (await locked.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("minutes").GetInt32());

        env.Clock.Advance(TimeSpan.FromMinutes(16));
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(http, user, DatabaseFixture.TestPassword)).StatusCode);
    }

    [Fact]
    public async Task A_second_lock_without_a_success_between_doubles_and_a_success_starts_over()
    {
        await using var env = Start();
        var user = await NewUserAsync(env);
        // Device sign-ins set no cookie. With a browser cookie of a live session, a further sign-in POST without the CSRF
        // token is refused with 403 (login CSRF protection) — intended, and not what this test is about.
        using var http = env.Http();

        async Task<HttpResponseMessage> FailFiveThenTry()
        {
            for (var i = 0; i < 5; i++)
            {
                Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(http, user, "wrong-password-xx", "device")).StatusCode);
            }

            return await LoginAsync(http, user, DatabaseFixture.TestPassword, "device");
        }

        async Task<int> LockedMinutes(HttpResponseMessage r)
        {
            Assert.Equal(HttpStatusCode.Locked, r.StatusCode);
            return (await r.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("minutes").GetInt32();
        }

        Assert.Equal(15, await LockedMinutes(await FailFiveThenTry()));
        env.Clock.Advance(TimeSpan.FromMinutes(16));
        Assert.Equal(30, await LockedMinutes(await FailFiveThenTry())); // locks remembered for a week: 15 × 2
        env.Clock.Advance(TimeSpan.FromMinutes(31));
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(http, user, DatabaseFixture.TestPassword, "device")).StatusCode);
        Assert.Equal(15, await LockedMinutes(await FailFiveThenTry())); // a success clears the record (legacy security.cjs line 353)
    }

    [Fact]
    public async Task With_a_live_browser_session_a_sign_in_post_without_csrf_is_refused()
    {
        await using var env = Start();
        var user = await NewUserAsync(env);
        using var http = env.Http();
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(http, user, DatabaseFixture.TestPassword)).StatusCode);
        var again = await LoginAsync(http, user, DatabaseFixture.TestPassword);
        Assert.Equal(HttpStatusCode.Forbidden, again.StatusCode);
        Assert.Equal("identity.csrf", await CodeAsync(again));
    }

    [Fact]
    public async Task An_unknown_name_locks_exactly_like_a_real_one()
    {
        await using var env = Start();
        using var http = env.Http();
        var ghost = "ghost" + Guid.NewGuid().ToString("N")[..8];
        for (var i = 0; i < 5; i++)
        {
            var r = await LoginAsync(http, ghost, "whatever-password-1");
            Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
            Assert.Equal("identity.invalid_credentials", await CodeAsync(r));
        }

        var locked = await LoginAsync(http, ghost, "whatever-password-1");
        Assert.Equal(HttpStatusCode.Locked, locked.StatusCode); // recorded: 423 for a name that does not exist
        var injected = await LoginAsync(http, "admin' OR '1'='1", "x");
        Assert.Equal(HttpStatusCode.Unauthorized, injected.StatusCode); // recorded: 401, the text is data
    }

    [Fact]
    public async Task A_session_ends_after_60_idle_minutes()
    {
        await using var env = Start();
        var user = await NewUserAsync(env);
        using var http = await DeviceAsync(env, user);
        env.Clock.Advance(TimeSpan.FromMinutes(59));
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("v1/identity/me", Ct)).StatusCode);
        env.Clock.Advance(TimeSpan.FromMinutes(59));
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("v1/identity/me", Ct)).StatusCode); // activity moved the idle window
        env.Clock.Advance(TimeSpan.FromMinutes(61));
        var idle = await http.GetAsync("v1/identity/me", Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, idle.StatusCode);
        Assert.Equal("session.idle", await CodeAsync(idle));
        Assert.Equal("session.unknown", await CodeAsync(await http.GetAsync("v1/identity/me", Ct))); // ended for good
    }

    [Fact]
    public async Task A_session_ends_8_hours_after_sign_in_even_when_active()
    {
        await using var env = Start();
        var user = await NewUserAsync(env);
        using var http = await DeviceAsync(env, user);
        for (var i = 0; i < 9; i++)
        {
            env.Clock.Advance(TimeSpan.FromMinutes(50));
            Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("v1/identity/me", Ct)).StatusCode); // 450 minutes
        }

        env.Clock.Advance(TimeSpan.FromMinutes(31)); // 481 minutes
        var old = await http.GetAsync("v1/identity/me", Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, old.StatusCode);
        Assert.Equal("session.absolute", await CodeAsync(old));
    }

    [Fact]
    public async Task Sessions_are_listed_and_signed_out_one_by_one_but_not_the_current_one()
    {
        await using var env = Start();
        var user = await NewUserAsync(env);
        using var a = await DeviceAsync(env, user);
        using var b = await DeviceAsync(env, user);
        var list = (await a.GetFromJsonAsync<JsonElement>("v1/identity/sessions", Ct)).GetProperty("sessions").EnumerateArray().ToList();
        Assert.Equal(2, list.Count);
        var current = list.Single(s => s.GetProperty("current").GetBoolean()).GetProperty("id").GetGuid();
        var other = list.Single(s => !s.GetProperty("current").GetBoolean()).GetProperty("id").GetGuid();

        var self = await a.DeleteAsync($"v1/identity/sessions/{current}", Ct);
        Assert.Equal("identity.session_is_current", await CodeAsync(self));
        Assert.Equal(HttpStatusCode.NoContent, (await a.DeleteAsync($"v1/identity/sessions/{other}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await b.GetAsync("v1/identity/me", Ct)).StatusCode); // recorded: the other side gets 401
        Assert.Equal(HttpStatusCode.NotFound, (await a.DeleteAsync($"v1/identity/sessions/{Guid.NewGuid()}", Ct)).StatusCode);

        var stranger = await NewUserAsync(env);
        using var s = await DeviceAsync(env, stranger);
        Assert.Equal(HttpStatusCode.NotFound, (await s.DeleteAsync($"v1/identity/sessions/{current}", Ct)).StatusCode); // someone else's: 404
        Assert.Equal(HttpStatusCode.OK, (await a.GetAsync("v1/identity/me", Ct)).StatusCode);
    }

    [Fact]
    public async Task Sign_out_ends_the_session_and_sign_out_others_keeps_only_the_current_one()
    {
        await using var env = Start();
        var user = await NewUserAsync(env);
        using var a = await DeviceAsync(env, user);
        using var b = await DeviceAsync(env, user);
        using var c = await DeviceAsync(env, user);
        var others = await (await a.PostAsync("v1/identity/sessions:sign-out-others", null, Ct)).Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(2, others.GetProperty("signedOut").GetInt32());
        Assert.Equal(HttpStatusCode.Unauthorized, (await b.GetAsync("v1/identity/me", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync("v1/identity/me", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await a.DeleteAsync("v1/identity/sessions/current", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await a.GetAsync("v1/identity/me", Ct)).StatusCode);
    }

    [Fact]
    public async Task Password_policy_refuses_common_username_repeated_short_and_reused_passwords()
    {
        await using var env = Start();
        var user = await NewUserAsync(env, "Strong-Pass-2026");
        using var http = env.Http();
        var body = await (await LoginAsync(http, user, "Strong-Pass-2026", "device")).Content.ReadFromJsonAsync<JsonElement>(Ct);
        http.DefaultRequestHeaders.Authorization = new("Bearer", body.GetProperty("deviceToken").GetString());

        async Task<HttpResponseMessage> Change(string current, string next) =>
            await http.PostAsJsonAsync("v1/identity/password", new { currentPassword = current, newPassword = next }, Ct);

        Assert.Equal("identity.password_common", await CodeAsync(await Change("Strong-Pass-2026", "password123456"))); // recorded code: password_common
        Assert.Equal("identity.password_username", await CodeAsync(await Change("Strong-Pass-2026", user + "2026!!"))); // recorded: password_username
        Assert.Equal("identity.password_common", await CodeAsync(await Change("Strong-Pass-2026", "aaaaaaaaaaaaaa"))); // recorded: repetition answers password_common
        Assert.Equal("identity.password_length", await CodeAsync(await Change("Strong-Pass-2026", "Short-1!")));
        Assert.Equal(HttpStatusCode.NoContent, (await Change("Strong-Pass-2026", "Second-Pass-2026")).StatusCode); // recorded: 200 (ours: 204)
        Assert.Equal("identity.password_history", await CodeAsync(await Change("Second-Pass-2026", "Strong-Pass-2026"))); // recorded: password_history
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(env.Http(), user, "Second-Pass-2026")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(env.Http(), user, "Strong-Pass-2026")).StatusCode);
    }

    [Fact]
    public async Task Guessing_through_the_change_password_form_counts_toward_the_lockout()
    {
        await using var env = Start();
        var user = await NewUserAsync(env);
        using var http = await DeviceAsync(env, user);
        for (var i = 0; i < 5; i++)
        {
            var wrong = await http.PostAsJsonAsync("v1/identity/password", new { currentPassword = "nope-nope-nope", newPassword = "another-password-9" }, Ct);
            Assert.Equal("identity.password_current_wrong", await CodeAsync(wrong));
        }

        var locked = await LoginAsync(env.Http(), user, DatabaseFixture.TestPassword);
        Assert.Equal(HttpStatusCode.Locked, locked.StatusCode); // recorded (BR-SEC10): 423 after five wrong current passwords
    }

    [Fact]
    public async Task Changing_the_password_signs_out_the_other_sessions()
    {
        await using var env = Start();
        var user = await NewUserAsync(env);
        using var a = await DeviceAsync(env, user);
        using var b = await DeviceAsync(env, user);
        Assert.Equal(HttpStatusCode.NoContent, (await a.PostAsJsonAsync("v1/identity/password", new { currentPassword = DatabaseFixture.TestPassword, newPassword = "Renewed-Pass-2026" }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await a.GetAsync("v1/identity/me", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await b.GetAsync("v1/identity/me", Ct)).StatusCode);
    }

    [Fact]
    public async Task The_database_holds_salted_hashes_never_passwords_or_tokens()
    {
        await using var env = Start();
        var user = await NewUserAsync(env);
        var token = (await (await LoginAsync(env.Http(), user, DatabaseFixture.TestPassword, "device")).Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("deviceToken").GetString()!;
        await using var cmd = fx.Pg.Admin.CreateCommand(
            "SELECT u.password_hash, (SELECT count(*) FROM t_shabeel.sessions s WHERE s.token_hash = @tok) FROM t_shabeel.users u WHERE u.username = @u");
        cmd.Parameters.AddWithValue("u", user);
        cmd.Parameters.AddWithValue("tok", token);
        await using var r = await cmd.ExecuteReaderAsync(Ct);
        Assert.True(await r.ReadAsync(Ct));
        var hash = r.GetString(0);
        Assert.StartsWith("pbkdf2-sha256$" + DatabaseFixture.TestIterations + "$", hash, StringComparison.Ordinal);
        Assert.DoesNotContain(DatabaseFixture.TestPassword, hash, StringComparison.Ordinal);
        Assert.Equal(0L, r.GetInt64(1)); // the raw token is not stored, only its SHA-256
    }

    [Fact]
    public async Task A_device_token_works_without_csrf_and_only_in_its_own_tenant()
    {
        await using var env = Start();
        var user = await NewUserAsync(env);
        using var http = await DeviceAsync(env, user);
        var client = new EstrApiClient(http, null, http.DefaultRequestHeaders.Authorization!.Parameter);
        Assert.False((await client.CreatePingAsync("جهاز", Guid.NewGuid().ToString(), Ct)).Replayed);
        using var foreign = env.Http(PostgresFixture.OtherHost);
        foreign.DefaultRequestHeaders.Authorization = http.DefaultRequestHeaders.Authorization;
        Assert.Equal(HttpStatusCode.Unauthorized, (await foreign.GetAsync("v1/identity/me", Ct)).StatusCode);
    }
}
