using System.Security.Cryptography;
using Npgsql;
using Testcontainers.PostgreSql;

namespace Estr.IntegrationTests;

[CollectionDefinition(Name)]
public sealed class SyncSpikeSharedCluster : ICollectionFixture<SyncSpikeCluster>
{
    public const string Name = "SyncSpike";
}

/// <summary>
/// Three real PostgreSQL servers, one per role (centre, site A, site B), each in its own postgres:18 container, so that no transaction,
/// lock or sequence is shared between a site and the centre: the only coupling is the messages the harness carries.
/// With ESTR_TEST_PG_EXTERNAL=1 (GitHub's Windows runner cannot run Linux containers) the three roles are three databases on the external server;
/// that mode is reported, never silent. Each test gets three fresh databases through <see cref="NewWorldAsync"/>.
/// </summary>
public sealed class SyncSpikeCluster : IAsyncLifetime
{
    private readonly List<PostgreSqlContainer> containers = [];
    private readonly NpgsqlConnectionStringBuilder[] servers = new NpgsqlConnectionStringBuilder[3];

    public string Mode { get; private set; } = string.Empty;

    public string ServerVersion { get; private set; } = string.Empty;

    public async ValueTask InitializeAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        if (Environment.GetEnvironmentVariable("ESTR_TEST_PG_EXTERNAL") == "1")
        {
            await StartExternalAsync(ct);
        }
        else
        {
            await StartContainersAsync(ct);
        }

        await using var probe = await OpenAsync(servers[0], ct);
        await using var cmd = new NpgsqlCommand("SHOW server_version", probe);
        ServerVersion = (string)(await cmd.ExecuteScalarAsync(ct))!;
        TestContext.Current.SendDiagnosticMessage($"[estr-sync-spike] mode={Mode} PostgreSQL {ServerVersion}");
    }

    public async ValueTask DisposeAsync()
    {
        NpgsqlConnection.ClearAllPools();
        foreach (var c in containers)
        {
            await c.DisposeAsync();
        }
    }

    /// <summary>Three fresh databases: centre, site A, site B. Dropped by <see cref="SyncWorld.DisposeAsync"/>.</summary>
    public async Task<SyncWorld> NewWorldAsync(CancellationToken ct)
    {
        var suffix = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(4));
        var centre = await CreateDatabaseAsync(servers[0], "centre_" + suffix, SyncSpikeSchema.Centre, ct);
        var a = await CreateDatabaseAsync(servers[1], "site_a_" + suffix, SyncSpikeSchema.Site, ct);
        var b = await CreateDatabaseAsync(servers[2], "site_b_" + suffix, SyncSpikeSchema.Site, ct);
        return new SyncWorld(centre, a, b);
    }

    private async Task StartContainersAsync(CancellationToken ct)
    {
        Mode = "three containers postgres:18";
        for (var i = 0; i < 3; i++)
        {
            var password = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));
            containers.Add(new PostgreSqlBuilder("postgres:18").WithPassword(password).Build());
        }

        await Task.WhenAll(containers.Select(c => c.StartAsync(ct)));
        for (var i = 0; i < 3; i++)
        {
            servers[i] = new NpgsqlConnectionStringBuilder(containers[i].GetConnectionString()) { Database = "postgres" };
        }
    }

    private Task StartExternalAsync(CancellationToken ct)
    {
        var cs = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("ESTR_TEST_PG") ?? "Host=localhost;Port=5432;Username=postgres");
        if (string.IsNullOrEmpty(cs.Password))
        {
            cs.Password = Environment.GetEnvironmentVariable("ESTR_TEST_PG_PASSWORD")
                ?? throw new InvalidOperationException("ESTR_TEST_PG_EXTERNAL=1 needs ESTR_TEST_PG_PASSWORD.");
        }

        cs.Database = "postgres";
        Mode = "external server, three databases (not three servers)";
        for (var i = 0; i < 3; i++)
        {
            servers[i] = cs;
        }

        ct.ThrowIfCancellationRequested();
        return Task.CompletedTask;
    }

    private static async Task<NpgsqlConnection> OpenAsync(NpgsqlConnectionStringBuilder cs, CancellationToken ct)
    {
        var conn = new NpgsqlConnection(cs.ConnectionString);
        await conn.OpenAsync(ct);
        return conn;
    }

    private static async Task<SyncDatabase> CreateDatabaseAsync(NpgsqlConnectionStringBuilder server, string name, string schemaSql, CancellationToken ct)
    {
        await using (var admin = await OpenAsync(server, ct))
        await using (var create = new NpgsqlCommand($"CREATE DATABASE {name}", admin))
        {
            await create.ExecuteNonQueryAsync(ct);
        }

        var cs = new NpgsqlConnectionStringBuilder(server.ConnectionString) { Database = name, MaxPoolSize = 100 };
        var source = NpgsqlDataSource.Create(cs.ConnectionString);
        await using (var cmd = source.CreateCommand(schemaSql))
        {
            await cmd.ExecuteNonQueryAsync(ct);
        }

        return new SyncDatabase(server, name, source);
    }
}

public sealed class SyncDatabase(NpgsqlConnectionStringBuilder server, string name, NpgsqlDataSource source) : IAsyncDisposable
{
    public NpgsqlDataSource Source { get; } = source;

    public string Name { get; } = name;

    public async ValueTask DisposeAsync()
    {
        await Source.DisposeAsync();
        NpgsqlConnection.ClearAllPools();
        await using var admin = new NpgsqlConnection(server.ConnectionString);
        await admin.OpenAsync();
        await using var drop = new NpgsqlCommand($"DROP DATABASE IF EXISTS {Name} WITH (FORCE)", admin);
        await drop.ExecuteNonQueryAsync();
    }
}

/// <summary>One centre and two sites, plus the harness objects that talk to them.</summary>
public sealed class SyncWorld(SyncDatabase centreDb, SyncDatabase aDb, SyncDatabase bDb) : IAsyncDisposable
{
    public SyncCentre Centre { get; } = new(centreDb.Source);

    public SyncSite A { get; } = new("site-a", aDb.Source);

    public SyncSite B { get; } = new("site-b", bDb.Source);

    public NpgsqlDataSource CentreSource => centreDb.Source;

    public async ValueTask DisposeAsync()
    {
        await centreDb.DisposeAsync();
        await aDb.DisposeAsync();
        await bDb.DisposeAsync();
    }
}

public static class SyncSpikeSchema
{
    public const string Site = """
        CREATE TABLE site_counter (site_id text PRIMARY KEY, last_seq bigint NOT NULL);
        CREATE TABLE outbox (
          operation_id uuid PRIMARY KEY, site_id text NOT NULL, seq bigint NOT NULL, kind text NOT NULL, record_id uuid NOT NULL,
          payload jsonb NOT NULL, depends_on uuid[] NOT NULL DEFAULT '{}', dependency_check text NOT NULL, merge_policy text NOT NULL,
          schema_version int NOT NULL, created_at timestamptz NOT NULL,
          status text NOT NULL DEFAULT 'pending' CHECK (status IN ('pending','sent','acked','refused')),
          UNIQUE (site_id, seq));
        CREATE TABLE local_doc (
          operation_id uuid PRIMARY KEY REFERENCES outbox, kind text NOT NULL, amount numeric(19,4),
          state text NOT NULL CHECK (state IN ('tentative','committed','rejected','compensated','parked')), reason text, link text,
          CHECK (state <> 'rejected' OR reason IS NOT NULL));
        CREATE TABLE local_stock (item text PRIMARY KEY, qty numeric(19,4) NOT NULL);
        CREATE TABLE local_correction (message_id uuid PRIMARY KEY, operation_id uuid NOT NULL, item text NOT NULL, centre_balance numeric(19,4) NOT NULL, local_after numeric(19,4) NOT NULL);
        CREATE TABLE site_inbox (message_id uuid PRIMARY KEY);
        CREATE TABLE site_rejection (message_id uuid PRIMARY KEY, operation_id uuid NOT NULL, reason_code text NOT NULL, reason text NOT NULL, link text);
        """;

    public const string Centre = """
        CREATE TABLE centre_counter (id int PRIMARY KEY CHECK (id = 1), last_committed_seq bigint NOT NULL);
        INSERT INTO centre_counter VALUES (1, 0);
        CREATE SEQUENCE committed_seq_alt;
        CREATE TABLE site_cursor (site_id text PRIMARY KEY, next_seq bigint NOT NULL DEFAULT 1);
        CREATE TABLE inbox (
          operation_id uuid PRIMARY KEY, site_id text NOT NULL, seq bigint NOT NULL, kind text NOT NULL, record_id uuid NOT NULL,
          payload jsonb NOT NULL, depends_on uuid[] NOT NULL, dependency_check text NOT NULL, merge_policy text NOT NULL,
          schema_version int NOT NULL, created_at timestamptz NOT NULL, fingerprint text NOT NULL, received_at timestamptz NOT NULL,
          outcome text NOT NULL CHECK (outcome IN ('committed','rejected','compensated','parked')),
          parked_kind text CHECK (parked_kind IN ('gap','wait')), holds_order boolean NOT NULL DEFAULT false, reason_code text, reason text, link text,
          correction jsonb, committed_seq bigint UNIQUE, exception_id bigint,
          CHECK (outcome <> 'rejected' OR reason IS NOT NULL),
          CHECK ((outcome = 'parked') = (parked_kind IS NOT NULL)),
          UNIQUE (site_id, seq));
        CREATE INDEX inbox_gap ON inbox (site_id, seq) WHERE parked_kind = 'gap';
        CREATE INDEX inbox_wait ON inbox (site_id, seq) WHERE parked_kind = 'wait';
        CREATE TABLE rejection_log (
          message_id uuid PRIMARY KEY, operation_id uuid NOT NULL, site_id text NOT NULL, seq bigint NOT NULL, fingerprint text NOT NULL,
          reason_code text NOT NULL, reason text NOT NULL, link text, received_at timestamptz NOT NULL,
          UNIQUE (operation_id, site_id, fingerprint));
        CREATE TABLE effect_ledger (operation_id uuid PRIMARY KEY, kind text NOT NULL);
        CREATE TABLE outbound_result (
          n bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY, message_id uuid NOT NULL UNIQUE, site_id text NOT NULL, operation_id uuid NOT NULL,
          outcome text NOT NULL, reason_code text, reason text, link text, committed_seq bigint,
          scope text NOT NULL DEFAULT 'operation' CHECK (scope IN ('operation','delivery')), correction jsonb, delivered boolean NOT NULL DEFAULT false,
          CHECK (outcome <> 'rejected' OR reason IS NOT NULL));
        CREATE TABLE exception_item (
          id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY, operation_id uuid, site_id text, kind text NOT NULL, reason text NOT NULL,
          owner_role text NOT NULL, raised_at timestamptz NOT NULL);
        CREATE TABLE budget_line (
          record_id uuid PRIMARY KEY, limit_amount numeric(19,4) NOT NULL, committed numeric(19,4) NOT NULL DEFAULT 0,
          CHECK (committed <= limit_amount));
        CREATE TABLE commitment (
          operation_id uuid PRIMARY KEY, record_id uuid NOT NULL REFERENCES budget_line, site_id text NOT NULL,
          amount numeric(19,4) NOT NULL CHECK (amount > 0));
        CREATE TABLE stock_balance (item text PRIMARY KEY, qty numeric(19,4) NOT NULL);
        CREATE TABLE stock_move (
          id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY, operation_id uuid, item text NOT NULL, site_id text, qty numeric(19,4) NOT NULL,
          kind text NOT NULL CHECK (kind IN ('opening','issue','adjustment')), UNIQUE (operation_id, kind));
        CREATE TABLE time_entry (operation_id uuid PRIMARY KEY, site_id text NOT NULL, hours numeric(19,4) NOT NULL);
        CREATE TABLE fiscal_period (period text PRIMARY KEY, closed boolean NOT NULL);
        CREATE TABLE payment (operation_id uuid PRIMARY KEY, site_id text NOT NULL, period text NOT NULL REFERENCES fiscal_period, amount numeric(19,4) NOT NULL);
        CREATE TABLE authority (site_id text PRIMARY KEY, limit_amount numeric(19,4) NOT NULL, expires_at timestamptz NOT NULL);
        CREATE TABLE approval (operation_id uuid PRIMARY KEY, site_id text NOT NULL, amount numeric(19,4) NOT NULL);
        CREATE TABLE transfer (operation_id uuid PRIMARY KEY, from_site text NOT NULL, item text NOT NULL, qty numeric(19,4) NOT NULL);
        CREATE TABLE transfer_receipt (operation_id uuid PRIMARY KEY, dispatch_operation_id uuid NOT NULL, site_id text NOT NULL);
        CREATE TABLE record_owner (record_id uuid PRIMARY KEY, owner_site text NOT NULL, version int NOT NULL DEFAULT 1, body text NOT NULL DEFAULT '');
        CREATE TABLE doc_edit (operation_id uuid PRIMARY KEY, record_id uuid NOT NULL REFERENCES record_owner, body text NOT NULL);
        """;
}
