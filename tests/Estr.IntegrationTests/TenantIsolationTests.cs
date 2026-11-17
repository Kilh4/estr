using System.Net;
using Estr.ApiClient;
using Estr.Testing;
using Npgsql;

namespace Estr.IntegrationTests;

/// <summary>Constitution 9 and 15: a tenant's rows are unreachable from another tenant, through the API and through a direct connection (RLS).</summary>
public sealed class TenantIsolationTests(DatabaseFixture fx)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Another_tenant_gets_404_for_a_ping_it_does_not_own()
    {
        var created = await (await fx.SignedInAsync(PostgresFixture.ShabeelHost)).CreatePingAsync("خاص بشبيل", Guid.NewGuid().ToString(), Ct);
        using var other = await fx.AuthorizedHttpAsync(PostgresFixture.OtherHost);
        var response = await other.GetAsync($"v1/diagnostics/pings/{created.Id}", Ct);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Rls_hides_rows_when_the_schema_is_reached_with_another_tenant_set()
    {
        await (await fx.SignedInAsync(PostgresFixture.ShabeelHost)).CreatePingAsync("مرئي لشبيل فقط", Guid.NewGuid().ToString(), Ct);

        await using var conn = await fx.Pg.App.OpenConnectionAsync(Ct);
        await using var tx = await conn.BeginTransactionAsync(Ct);
        await using (var set = new NpgsqlCommand("SELECT set_config('app.tenant_id', @t, true)", conn, tx))
        {
            set.Parameters.AddWithValue("t", fx.Pg.Other.Id.ToString());
            await set.ExecuteNonQueryAsync(Ct);
        }

        await using var select = new NpgsqlCommand("SELECT count(*) FROM t_shabeel.ping", conn, tx);
        Assert.Equal(0L, await select.ExecuteScalarAsync(Ct));
    }

    [Fact]
    public async Task Rls_hides_everything_when_no_tenant_is_set()
    {
        await (await fx.SignedInAsync(PostgresFixture.ShabeelHost)).CreatePingAsync("بلا سياق", Guid.NewGuid().ToString(), Ct);
        await using var conn = await fx.Pg.App.OpenConnectionAsync(Ct);
        foreach (var table in new[] { "ping", "audit_log", "outbox", "idempotency_keys", "audit_chain_head", "users", "sessions", "login_throttle", "password_history", "security_policy" })
        {
            await using var select = new NpgsqlCommand($"SELECT count(*) FROM t_shabeel.{table}", conn);
            Assert.Equal(0L, await select.ExecuteScalarAsync(Ct));
        }
    }

    [Fact]
    public async Task Rls_refuses_a_row_written_for_another_tenant()
    {
        await using var conn = await fx.Pg.App.OpenConnectionAsync(Ct);
        await using var tx = await conn.BeginTransactionAsync(Ct);
        await using (var set = new NpgsqlCommand("SELECT set_config('app.tenant_id', @t, true)", conn, tx))
        {
            set.Parameters.AddWithValue("t", fx.Pg.Other.Id.ToString());
            await set.ExecuteNonQueryAsync(Ct);
        }

        await using var insert = new NpgsqlCommand("INSERT INTO t_shabeel.ping (id, tenant_id, message, created_by, created_at) VALUES (gen_random_uuid(), @t, 'x', 'test', now())", conn, tx);
        insert.Parameters.AddWithValue("t", fx.Pg.Shabeel.Id.Value);
        var ex = await Assert.ThrowsAsync<PostgresException>(() => insert.ExecuteNonQueryAsync(Ct));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, ex.SqlState);
    }

    [Fact]
    public async Task A_session_of_one_tenant_is_unknown_in_another()
    {
        var token = await fx.TokenAsync(PostgresFixture.ShabeelHost);
        var foreign = new EstrApiClient(fx.Client(PostgresFixture.OtherHost), null, token);
        var ex = await Assert.ThrowsAsync<EstrApiException>(() => foreign.CreatePingAsync("عبور", Guid.NewGuid().ToString(), Ct));
        Assert.Equal(401, ex.Status);
    }

    [Fact]
    public async Task Application_role_cannot_bypass_rls()
    {
        await using var cmd = fx.Pg.Admin.CreateCommand("SELECT rolsuper, rolbypassrls FROM pg_roles WHERE rolname = @r");
        cmd.Parameters.AddWithValue("r", fx.Pg.AppRole);
        await using var r = await cmd.ExecuteReaderAsync(Ct);
        Assert.True(await r.ReadAsync(Ct));
        Assert.False(r.GetBoolean(0));
        Assert.False(r.GetBoolean(1));
    }

    [Fact]
    public async Task Verify_reports_rls_on_every_tenant_table()
    {
        // Other test classes break tenants of their own on purpose (VerifyDetectsTests); judge only the ones this class owns.
        var findings = (await fx.Pg.Migrator.VerifyAsync(Ct))
            .Where(f => f.Subject.StartsWith("t_shabeel", StringComparison.Ordinal) || f.Subject.StartsWith("t_other", StringComparison.Ordinal) || f.Subject.StartsWith("platform", StringComparison.Ordinal))
            .ToList();
        Assert.DoesNotContain(findings, f => f.Area == "rls");
        Assert.DoesNotContain(findings, f => f.Area == "migration");
    }
}
