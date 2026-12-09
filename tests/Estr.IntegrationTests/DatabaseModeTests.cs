namespace Estr.IntegrationTests;

/// <summary>Owner rule: integration tests run on a real PostgreSQL 18 in a Testcontainers container; an external server only when ESTR_TEST_PG_EXTERNAL=1 says so.</summary>
public sealed class DatabaseModeTests(DatabaseFixture fx, ITestOutputHelper output)
{
    [Fact]
    public async Task The_database_server_mode_is_explicit_and_is_reported()
    {
        var external = Environment.GetEnvironmentVariable("ESTR_TEST_PG_EXTERNAL") == "1";
        await using var version = fx.Pg.Admin.CreateCommand("SHOW server_version");
        var serverVersion = (string?)await version.ExecuteScalarAsync(TestContext.Current.CancellationToken);
        output.WriteLine($"[estr-tests] PostgreSQL mode: {fx.Pg.ServerMode}; server_version {serverVersion}");

        Assert.Equal(external ? "external" : "container", fx.Pg.ServerMode);
        Assert.StartsWith("18", serverVersion, StringComparison.Ordinal);
    }
}
