using System.Security.Cryptography;
using Npgsql;
using Testcontainers.PostgreSql;

namespace Estr.Testing;

/// <summary>
/// The PostgreSQL server the tests run on, shared by every <see cref="PostgresFixture"/> of the process and released when the last one is disposed.
/// Default: a fresh postgres:18 container (the image CI's Linux job used before) with a random password and a random host port, removed at the end.
/// External mode, only when ESTR_TEST_PG_EXTERNAL=1: the server named by ESTR_TEST_PG with the password from ESTR_TEST_PG_PASSWORD
/// (GitHub's Windows runner cannot run Linux containers). There is never a silent fallback between the two.
/// </summary>
internal sealed class PostgresServer : IAsyncDisposable
{
    internal const string Image = "postgres:18";
    internal const string ExternalSwitch = "ESTR_TEST_PG_EXTERNAL";

    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static PostgresServer? current;
    private static int users;

    private readonly PostgreSqlContainer? container;

    private PostgresServer(NpgsqlConnectionStringBuilder superuser, PostgreSqlContainer? container, string mode)
    {
        Superuser = superuser;
        this.container = container;
        Mode = mode;
    }

    /// <summary>Connection to the maintenance database as a superuser. Callers copy it before changing it.</summary>
    internal NpgsqlConnectionStringBuilder Superuser { get; }

    internal string Mode { get; }

    internal static async Task<PostgresServer> AcquireAsync(CancellationToken cancellationToken)
    {
        await Gate.WaitAsync(cancellationToken);
        try
        {
            current ??= await StartAsync(cancellationToken);
            users++;
            return current;
        }
        finally
        {
            Gate.Release();
        }
    }

    internal static async Task ReleaseAsync()
    {
        await Gate.WaitAsync();
        try
        {
            if (--users == 0 && current is not null)
            {
                await current.DisposeAsync();
                current = null;
            }
        }
        finally
        {
            Gate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (container is not null)
        {
            await container.DisposeAsync();
            Report($"[estr-tests] PostgreSQL mode: CONTAINER {Image} stopped and removed.");
        }
    }

    private static async Task<PostgresServer> StartAsync(CancellationToken cancellationToken)
    {
        if (Environment.GetEnvironmentVariable(ExternalSwitch) == "1")
        {
            return StartExternal();
        }

        var password = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));
        PostgreSqlContainer? container = null;
        try
        {
            container = new PostgreSqlBuilder(Image).WithPassword(password).Build();
            await container.StartAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            if (container is not null)
            {
                await container.DisposeAsync();
            }

            throw new InvalidOperationException(
                $"Integration tests need a real PostgreSQL ({Image}) in a Docker container, and Docker did not start it. " +
                $"Start Docker Desktop (Linux engine) and run the tests again. To use an existing server instead (GitHub's Windows runner), set {ExternalSwitch}=1 " +
                $"with ESTR_TEST_PG and ESTR_TEST_PG_PASSWORD. Cause: {ex.GetType().Name}: {ex.Message}", ex);
        }

        var cs = new NpgsqlConnectionStringBuilder(container.GetConnectionString()) { Database = "postgres" };
        Report($"[estr-tests] PostgreSQL mode: CONTAINER {Image} at {cs.Host}:{cs.Port} (random port, random password, removed at the end of the run).");
        return new PostgresServer(cs, container, "container");
    }

    private static PostgresServer StartExternal()
    {
        var cs = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("ESTR_TEST_PG") ?? "Host=localhost;Port=5432;Username=postgres");
        cs.Password = string.IsNullOrEmpty(cs.Password)
            ? Environment.GetEnvironmentVariable("ESTR_TEST_PG_PASSWORD")
                ?? throw new InvalidOperationException($"{ExternalSwitch}=1 needs ESTR_TEST_PG_PASSWORD (the superuser password of the server in ESTR_TEST_PG).")
            : cs.Password;
        cs.Database = "postgres";
        Report($"[estr-tests] PostgreSQL mode: EXTERNAL server {cs.Host}:{cs.Port} as {cs.Username} ({ExternalSwitch}=1; not a container).");
        return new PostgresServer(cs, null, "external");
    }

    private static void Report(string line)
    {
        Console.Out.WriteLine(line);
    }
}
