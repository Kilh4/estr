using Estr.Persistence;
using Estr.Testing;
using Npgsql;

namespace Estr.IntegrationTests;

/// <summary>
/// A tenant schema as an older build left it: the released tenant scripts 1..<c>through</c> applied and recorded, the later
/// ones not. Used to test a migration against real rows written before it, with the real migrator afterwards.
/// </summary>
internal static class TenantAtVersion
{
    public static async Task<Guid> InstallAsync(PostgresFixture db, string code, int through, CancellationToken cancellationToken)
    {
        var id = Guid.NewGuid();
        var schema = Identifiers.Quote("t_" + code);
        await using var connection = await db.Admin.OpenConnectionAsync(cancellationToken);
        await using var tx = await connection.BeginTransactionAsync(cancellationToken);
        await using (var create = new NpgsqlCommand($"""
            INSERT INTO platform.tenants (id, code, host, schema_name, display_name)
                VALUES (@id, @code, @code || '.estr.test', 't_' || @code, @code);
            CREATE SCHEMA {schema};
            CREATE TABLE {schema}.schema_migrations (version integer PRIMARY KEY, name text NOT NULL, checksum char(64) NOT NULL,
                applied_at timestamptz NOT NULL DEFAULT now());
            """, connection, tx))
        {
            create.Parameters.AddWithValue("id", id);
            create.Parameters.AddWithValue("code", code);
            await create.ExecuteNonQueryAsync(cancellationToken);
        }

        await RunAsync(connection, tx, code, 1, through, cancellationToken);
        await using (var head = new NpgsqlCommand(
            "INSERT INTO audit_chain_head (tenant_id, last_seq, last_hash) VALUES (current_setting('app.tenant_id')::uuid, 0, @genesis)", connection, tx))
        {
            head.Parameters.AddWithValue("genesis", AuditChain.Genesis);
            await head.ExecuteNonQueryAsync(cancellationToken);
        }

        await tx.CommitAsync(cancellationToken);
        return id;
    }

    /// <summary>Applies and records the released scripts <paramref name="from"/>..<paramref name="through"/> only, in one transaction.</summary>
    public static async Task ApplyAsync(PostgresFixture db, string code, int from, int through, CancellationToken cancellationToken)
    {
        await using var connection = await db.Admin.OpenConnectionAsync(cancellationToken);
        await using var tx = await connection.BeginTransactionAsync(cancellationToken);
        await RunAsync(connection, tx, code, from, through, cancellationToken);
        await tx.CommitAsync(cancellationToken);
    }

    public static async Task<int> VersionAsync(PostgresFixture db, string code, CancellationToken cancellationToken)
    {
        await using var cmd = db.Admin.CreateCommand($"SELECT coalesce(max(version), 0) FROM {Identifiers.Quote("t_" + code)}.schema_migrations");
        return Assert.IsType<int>(await cmd.ExecuteScalarAsync(cancellationToken));
    }

    private static async Task RunAsync(NpgsqlConnection connection, NpgsqlTransaction tx, string code, int from, int through, CancellationToken cancellationToken)
    {
        await using (var scope = new NpgsqlCommand(
            $"SET LOCAL search_path TO {Identifiers.Quote("t_" + code)}; SELECT set_config('app.tenant_id', id::text, true), set_config('app.user_id', 'system', true) FROM platform.tenants WHERE code = @code",
            connection, tx))
        {
            scope.Parameters.AddWithValue("code", code);
            await scope.ExecuteNonQueryAsync(cancellationToken);
        }

        foreach (var script in SchemaMigrator.Scripts("tenant").Where(s => s.Version >= from && s.Version <= through))
        {
            await using var ddl = new NpgsqlCommand(script.Sql, connection, tx);
            await ddl.ExecuteNonQueryAsync(cancellationToken);
            await using var record = new NpgsqlCommand("INSERT INTO schema_migrations (version, name, checksum) VALUES (@v, @n, @c)", connection, tx);
            record.Parameters.AddWithValue("v", script.Version);
            record.Parameters.AddWithValue("n", script.Name);
            record.Parameters.AddWithValue("c", script.Checksum);
            await record.ExecuteNonQueryAsync(cancellationToken);
        }
    }
}
