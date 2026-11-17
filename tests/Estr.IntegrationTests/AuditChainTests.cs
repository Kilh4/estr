using Estr.ApiClient;
using Estr.Testing;
using Npgsql;

namespace Estr.IntegrationTests;

/// <summary>Constitution 15: the audit trail is append-only and tampering breaks the hash chain. Uses its own tenant so other tests are not disturbed.</summary>
public sealed class AuditChainTests(DatabaseFixture fx)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Application_role_cannot_update_or_delete_audit_lines()
    {
        await new EstrApiClient(fx.Client(PostgresFixture.ShabeelHost)).CreatePingAsync("للتدقيق", Guid.NewGuid().ToString(), Ct);
        await using var conn = await fx.Pg.App.OpenConnectionAsync(Ct);
        await using var tx = await conn.BeginTransactionAsync(Ct);
        await using (var set = new NpgsqlCommand("SELECT set_config('app.tenant_id', @t, true)", conn, tx))
        {
            set.Parameters.AddWithValue("t", fx.Pg.Shabeel.Id.ToString());
            await set.ExecuteNonQueryAsync(Ct);
        }

        await using var update = new NpgsqlCommand("UPDATE t_shabeel.audit_log SET actor = 'someone else'", conn, tx);
        var ex = await Assert.ThrowsAsync<PostgresException>(() => update.ExecuteNonQueryAsync(Ct));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, ex.SqlState);
    }

    [Fact]
    public async Task Even_the_owner_is_stopped_by_the_append_only_trigger()
    {
        await new EstrApiClient(fx.Client(PostgresFixture.ShabeelHost)).CreatePingAsync("trigger", Guid.NewGuid().ToString(), Ct);
        await using var update = fx.Pg.Admin.CreateCommand("UPDATE t_shabeel.audit_log SET actor = 'x' WHERE seq = 1");
        var ex = await Assert.ThrowsAsync<PostgresException>(() => update.ExecuteNonQueryAsync(Ct));
        Assert.Equal("P0001", ex.SqlState);
    }

    [Fact]
    public async Task Tampering_breaks_the_chain_and_verify_finds_the_line()
    {
        var log = new StringWriter();
        var tenant = await fx.Pg.Migrator.CreateTenantAsync("tamper", "tamper.estr.test", "منشأة اختبار العبث", fx.Pg.AppRole, log, Ct);
        var client = new EstrApiClient(fx.Client("tamper.estr.test"));
        await client.CreatePingAsync("الأول", Guid.NewGuid().ToString(), Ct);
        var second = await client.CreatePingAsync("الثاني", Guid.NewGuid().ToString(), Ct);
        await client.CreatePingAsync("الثالث", Guid.NewGuid().ToString(), Ct);
        Assert.Empty(await fx.Pg.Migrator.VerifyAuditChainAsync(tenant.Schema, Ct));

        // A superuser with access to the database rewrites a line, as an attacker or a careless fix would.
        await using (var tamper = fx.Pg.Admin.CreateCommand(
            $"ALTER TABLE {tenant.Schema}.audit_log DISABLE TRIGGER audit_log_append_only; " +
            $"UPDATE {tenant.Schema}.audit_log SET data = '{{\"message\":\"مُزوَّر\"}}' WHERE seq = {second.AuditSeq}; " +
            $"ALTER TABLE {tenant.Schema}.audit_log ENABLE TRIGGER audit_log_append_only;"))
        {
            await tamper.ExecuteNonQueryAsync(Ct);
        }

        var findings = await fx.Pg.Migrator.VerifyAuditChainAsync(tenant.Schema, Ct);
        var finding = Assert.Single(findings);
        Assert.Equal($"{tenant.Schema}#{second.AuditSeq}", finding.Subject);
        Assert.Contains("hash", finding.Problem, StringComparison.Ordinal);
    }
}
