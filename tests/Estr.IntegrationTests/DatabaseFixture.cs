using System.Collections.Concurrent;
using System.Net.Http.Headers;
using Estr.ApiClient;
using Estr.Kernel;
using Estr.Persistence;
using Estr.Platform.Access.Application;
using Estr.Platform.Identity.Application;
using Estr.Testing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

[assembly: AssemblyFixture(typeof(Estr.IntegrationTests.DatabaseFixture))]

namespace Estr.IntegrationTests;

/// <summary>One database for the whole test assembly, and the real API host on top of it.</summary>
public sealed class DatabaseFixture : IAsyncLifetime
{
    /// <summary>Passes the default policy (12+ characters, not common, not the user name).</summary>
    public const string TestPassword = "Estr-Test-Pass-2026!";

    /// <summary>Hashing cost for tests only; production keeps 600,000 (asserted in Estr.UnitTests). Every hash stores its own count.</summary>
    public const string TestIterations = "10000";

    private readonly ConcurrentDictionary<string, string> tokens = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim setup = new(1, 1);
    private PostgresFixture? pg;
    private WebApplicationFactory<Program>? api;

    /// <summary>
    /// The test host must not depend on the machine it runs on. Every option that production reads from the environment
    /// (the owner's dev API sets Estr__Audit__AnchorDirectory and Estr__Audit__AnchorKeyFile as user variables) is set here
    /// explicitly; a test that needs anchoring sets its own values after calling this.
    /// </summary>
    public static void ConfigureHermetic(IWebHostBuilder builder, string appConnectionString)
    {
        builder.UseSetting("ConnectionStrings:App", appConnectionString);
        builder.UseSetting("Estr:Outbox:Worker", "false");
        builder.UseSetting("Estr:Audit:Worker", "false");
        builder.UseSetting("Estr:Identity:Pbkdf2Iterations", TestIterations);
        builder.UseSetting("Estr:Audit:AnchorDirectory", string.Empty);
        builder.UseSetting("Estr:Audit:AnchorKeyFile", string.Empty);
        builder.UseEnvironment("Testing");
    }

    public PostgresFixture Pg => pg ?? throw new InvalidOperationException("fixture not initialised");

    public WebApplicationFactory<Program> Api => api ?? throw new InvalidOperationException("fixture not initialised");

    public HttpClient Client(string host)
    {
        var client = Api.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri($"http://{host}/") });
        return client;
    }

    /// <summary>Creates a user in the tenant of <paramref name="host"/> unless it exists.</summary>
    public async Task EnsureUserAsync(string host, string username, string password, IServiceProvider? services = null)
    {
        var sp = services ?? Api.Services;
        var tenant = await sp.GetRequiredService<TenantDirectory>().FindByHostAsync(host, TestContext.Current.CancellationToken)
            ?? throw new InvalidOperationException($"no tenant for host {host}");
        try
        {
            await sp.GetRequiredService<CreateUserHandler>().HandleAsync(
                new IdentityContext(tenant.Id, "system:test", "test-setup"), new CreateUser(username, "مستخدم الاختبار " + username, password), TestContext.Current.CancellationToken);
        }
        catch (DomainException ex) when (ex.Code == "identity.username_taken")
        {
            // already there
        }
    }

    /// <summary>
    /// Gives a role at the head office the way the migrator bootstraps a tenant (a system actor, outside the
    /// no-escalation rule). Holding it already is fine.
    /// </summary>
    public async Task BootstrapRoleAsync(string host, string username, string role, IServiceProvider? services = null)
    {
        var sp = services ?? Api.Services;
        var tenant = await sp.GetRequiredService<TenantDirectory>().FindByHostAsync(host, TestContext.Current.CancellationToken)
            ?? throw new InvalidOperationException($"no tenant for host {host}");
        await sp.GetRequiredService<AccessCommands>().BootstrapAsync(new IdentityContext(tenant.Id, "system:test", "test-setup"), username, role, TestContext.Current.CancellationToken);
    }

    /// <summary>A device token of the shared test user of this host's tenant (signed in once per host). It holds no role.</summary>
    public Task<string> TokenAsync(string host) => TokenAsync(host, "tester", systemAdmin: false);

    /// <summary>A device token of the tenant's test system administrator (role system_administrator at the head office).</summary>
    public Task<string> AdminTokenAsync(string host) => TokenAsync(host, "sysadmin", systemAdmin: true);

    /// <summary>A signed-in client of <paramref name="username"/>, created with the test password when missing.</summary>
    public async Task<HttpClient> UserHttpAsync(string host, string username)
    {
        await EnsureUserAsync(host, username, TestPassword);
        var client = new EstrApiClient(Client(host));
        await client.SignInAsync(username, TestPassword, TestContext.Current.CancellationToken);
        var http = Client(host);
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", client.DeviceToken);
        return http;
    }

    public async Task<HttpClient> AdminHttpAsync(string host)
    {
        var http = Client(host);
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await AdminTokenAsync(host));
        return http;
    }

    private async Task<string> TokenAsync(string host, string username, bool systemAdmin)
    {
        var slot = host + "|" + username;
        if (tokens.TryGetValue(slot, out var cached))
        {
            return cached;
        }

        await setup.WaitAsync(TestContext.Current.CancellationToken);
        try
        {
            if (tokens.TryGetValue(slot, out cached))
            {
                return cached;
            }

            await EnsureUserAsync(host, username, TestPassword);
            if (systemAdmin)
            {
                await BootstrapRoleAsync(host, username, "system_administrator");
            }

            var client = new EstrApiClient(Client(host));
            await client.SignInAsync(username, TestPassword, TestContext.Current.CancellationToken);
            tokens[slot] = client.DeviceToken!;
            return client.DeviceToken!;
        }
        finally
        {
            setup.Release();
        }
    }

    public async Task<EstrApiClient> SignedInAsync(string host) => new(Client(host), null, await TokenAsync(host));

    public async Task<HttpClient> AuthorizedHttpAsync(string host)
    {
        var http = Client(host);
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await TokenAsync(host));
        return http;
    }

    public async ValueTask InitializeAsync()
    {
        pg = await PostgresFixture.CreateAsync(TestContext.Current.CancellationToken);
        TestContext.Current.SendDiagnosticMessage($"[estr-tests] integration database on PostgreSQL server mode: {pg.ServerMode}");
        api = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            DatabaseFixture.ConfigureHermetic(b, pg.AppConnectionString);
        });
    }

    public async ValueTask DisposeAsync()
    {
        setup.Dispose();
        if (api is not null)
        {
            await api.DisposeAsync();
        }

        if (pg is not null)
        {
            await pg.DisposeAsync();
        }
    }
}
