using System.Security.Cryptography;
using Estr.Persistence;
using Npgsql;

namespace Estr.Testing;

/// <summary>
/// A fresh PostgreSQL database and application role for one test run, migrated with the real migrator, with two tenants.
/// Connection: ESTR_TEST_PG (default "Host=localhost;Port=5432;Username=postgres"); password from ESTR_TEST_PG_PASSWORD,
/// then ESTR_DEV_PG_SUPERPASSWORD, then PGPASSWORD. Nothing is written to a file.
/// </summary>
public sealed class PostgresFixture : IAsyncDisposable
{
    public const string ShabeelHost = "shabeel.estr.test";
    public const string OtherHost = "other.estr.test";

    private readonly NpgsqlDataSource server;

    private PostgresFixture(NpgsqlDataSource server, string database, string appRole, string adminConnection, string appConnection,
        NpgsqlDataSource admin, NpgsqlDataSource app, TenantInfo shabeel, TenantInfo other)
    {
        this.server = server;
        Database = database;
        AppRole = appRole;
        AdminConnectionString = adminConnection;
        AppConnectionString = appConnection;
        Admin = admin;
        App = app;
        Shabeel = shabeel;
        Other = other;
    }

    public string Database { get; }

    public string AppRole { get; }

    public string AdminConnectionString { get; }

    /// <summary>Connects as the application role: no superuser, no BYPASSRLS, so RLS applies.</summary>
    public string AppConnectionString { get; }

    public NpgsqlDataSource Admin { get; }

    public NpgsqlDataSource App { get; }

    public TenantInfo Shabeel { get; }

    public TenantInfo Other { get; }

    public SchemaMigrator Migrator => new(Admin);

    public static async Task<PostgresFixture> CreateAsync(CancellationToken cancellationToken = default)
    {
        var baseCs = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("ESTR_TEST_PG") ?? "Host=localhost;Port=5432;Username=postgres");
        if (string.IsNullOrEmpty(baseCs.Password))
        {
            baseCs.Password = Environment.GetEnvironmentVariable("ESTR_TEST_PG_PASSWORD")
                ?? Environment.GetEnvironmentVariable("ESTR_DEV_PG_SUPERPASSWORD")
                ?? Environment.GetEnvironmentVariable("PGPASSWORD")
                ?? throw new InvalidOperationException("Set ESTR_TEST_PG_PASSWORD (or PGPASSWORD) to the PostgreSQL test superuser password.");
        }

        var suffix = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(5));
        var database = "estr_t_" + suffix;
        var appRole = "estr_app_" + suffix;
        var appPassword = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));

        baseCs.Database = "postgres";
        var server = NpgsqlDataSource.Create(baseCs.ConnectionString);
        await using (var create = server.CreateCommand($"CREATE DATABASE {Identifiers.Quote(database)}"))
        {
            await create.ExecuteNonQueryAsync(cancellationToken);
        }

        await SchemaMigrator.EnsureApplicationRoleAsync(server, appRole, appPassword, cancellationToken);
        await using (var connect = server.CreateCommand($"GRANT CONNECT ON DATABASE {Identifiers.Quote(database)} TO {Identifiers.Quote(appRole)}"))
        {
            await connect.ExecuteNonQueryAsync(cancellationToken);
        }

        try
        {
            baseCs.Database = database;
            baseCs.Pooling = true;
            var adminCs = baseCs.ConnectionString;
            var admin = NpgsqlDataSource.Create(adminCs);
            var appCs = new NpgsqlConnectionStringBuilder(adminCs) { Username = appRole, Password = appPassword }.ConnectionString;
            var app = NpgsqlDataSource.Create(appCs);

            var migrator = new SchemaMigrator(admin);
            await migrator.ApplyAsync(appRole, TextWriter.Null, cancellationToken);
            var shabeel = await migrator.CreateTenantAsync("shabeel", ShabeelHost, "شركة شبيل العربية للمقاولات المحدودة", appRole, TextWriter.Null, cancellationToken);
            var other = await migrator.CreateTenantAsync("other", OtherHost, "منشأة أخرى للاختبار", appRole, TextWriter.Null, cancellationToken);
            return new PostgresFixture(server, database, appRole, adminCs, appCs, admin, app, shabeel, other);
        }
        catch
        {
            // Setup failed: leave nothing behind on the server.
            NpgsqlConnection.ClearAllPools();
            await using (var drop = server.CreateCommand($"DROP DATABASE IF EXISTS {Identifiers.Quote(database)} WITH (FORCE)"))
            {
                await drop.ExecuteNonQueryAsync(CancellationToken.None);
            }

            await using (var role = server.CreateCommand($"DROP ROLE IF EXISTS {Identifiers.Quote(appRole)}"))
            {
                await role.ExecuteNonQueryAsync(CancellationToken.None);
            }

            await server.DisposeAsync();
            throw;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await App.DisposeAsync();
        await Admin.DisposeAsync();
        NpgsqlConnection.ClearAllPools();
        await using (var drop = server.CreateCommand($"DROP DATABASE IF EXISTS {Identifiers.Quote(Database)} WITH (FORCE)"))
        {
            await drop.ExecuteNonQueryAsync();
        }

        await using (var role = server.CreateCommand($"DROP ROLE IF EXISTS {Identifiers.Quote(AppRole)}"))
        {
            await role.ExecuteNonQueryAsync();
        }

        await server.DisposeAsync();
    }
}
