using Estr.Testing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

[assembly: AssemblyFixture(typeof(Estr.IntegrationTests.DatabaseFixture))]

namespace Estr.IntegrationTests;

/// <summary>One database for the whole test assembly, and the real API host on top of it.</summary>
public sealed class DatabaseFixture : IAsyncLifetime
{
    private PostgresFixture? pg;
    private WebApplicationFactory<Program>? api;

    public PostgresFixture Pg => pg ?? throw new InvalidOperationException("fixture not initialised");

    public WebApplicationFactory<Program> Api => api ?? throw new InvalidOperationException("fixture not initialised");

    public HttpClient Client(string host)
    {
        var client = Api.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri($"http://{host}/") });
        return client;
    }

    public async ValueTask InitializeAsync()
    {
        pg = await PostgresFixture.CreateAsync(TestContext.Current.CancellationToken);
        api = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("ConnectionStrings:App", pg.AppConnectionString);
            b.UseSetting("Estr:Outbox:Worker", "false");
            b.UseEnvironment("Testing");
        });
    }

    public async ValueTask DisposeAsync()
    {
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
