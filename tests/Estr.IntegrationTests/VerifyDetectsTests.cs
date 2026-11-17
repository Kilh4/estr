
namespace Estr.IntegrationTests;

/// <summary>
/// The verifier must find what it claims to guard. Each test breaks one thing in a tenant of its own and expects the finding
/// (independent review, 2026-11-17: an "empty findings" assertion alone proves nothing).
/// </summary>
public sealed class VerifyDetectsTests(DatabaseFixture fx)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<Estr.Persistence.TenantInfo> FreshTenantAsync(string code) =>
        await fx.Pg.Migrator.CreateTenantAsync(code, $"{code}.estr.test", "منشأة اختبار " + code, fx.Pg.AppRole, TextWriter.Null, Ct);

    [Fact]
    public async Task A_table_without_rls_is_reported()
    {
        var t = await FreshTenantAsync("norls");
        await using (var cmd = fx.Pg.Admin.CreateCommand($"CREATE TABLE {t.Schema}.leaky (id int PRIMARY KEY, tenant_id uuid NOT NULL)"))
        {
            await cmd.ExecuteNonQueryAsync(Ct);
        }

        var findings = await fx.Pg.Migrator.VerifyAsync(Ct);
        Assert.Contains(findings, f => f.Area == "rls" && f.Subject == $"{t.Schema}.leaky" && f.Problem.Contains("not enabled", StringComparison.Ordinal));
        Assert.Contains(findings, f => f.Area == "rls" && f.Subject == $"{t.Schema}.leaky" && f.Problem == "no policy");
        await using var drop = fx.Pg.Admin.CreateCommand($"DROP TABLE {t.Schema}.leaky");
        await drop.ExecuteNonQueryAsync(Ct);
    }

    [Fact]
    public async Task An_edited_applied_migration_is_reported_and_apply_refuses()
    {
        var t = await FreshTenantAsync("edited");
        await using (var cmd = fx.Pg.Admin.CreateCommand($"UPDATE {t.Schema}.schema_migrations SET checksum = repeat('0', 64) WHERE version = 1"))
        {
            await cmd.ExecuteNonQueryAsync(Ct);
        }

        var findings = await fx.Pg.Migrator.VerifyAsync(Ct);
        Assert.Contains(findings, f => f.Area == "migration" && f.Subject.StartsWith(t.Schema + ":", StringComparison.Ordinal) && f.Problem.Contains("edited", StringComparison.Ordinal));
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => fx.Pg.Migrator.ApplyAsync(fx.Pg.AppRole, TextWriter.Null, Ct));
        Assert.Contains("edited after it ran", ex.Message, StringComparison.Ordinal);

        // put it back so later verifies in this run are clean
        var real = Estr.Persistence.SchemaMigrator.Scripts("tenant")[0].Checksum;
        await using var fix = fx.Pg.Admin.CreateCommand($"UPDATE {t.Schema}.schema_migrations SET checksum = @c WHERE version = 1");
        fix.Parameters.AddWithValue("c", real);
        await fix.ExecuteNonQueryAsync(Ct);
    }

    [Fact]
    public async Task Deleting_the_tail_of_the_audit_log_is_reported()
    {
        var t = await FreshTenantAsync("tail");
        var client = await fx.SignedInAsync($"{t.Code}.estr.test");
        await client.CreatePingAsync("الأول", Guid.NewGuid().ToString(), Ct);
        var last = await client.CreatePingAsync("الأخير", Guid.NewGuid().ToString(), Ct);
        Assert.Empty(await fx.Pg.Migrator.VerifyAuditChainAsync(t.Schema, Ct));

        await using (var cut = fx.Pg.Admin.CreateCommand(
            $"ALTER TABLE {t.Schema}.audit_log DISABLE TRIGGER audit_log_append_only; DELETE FROM {t.Schema}.audit_log WHERE seq = {last.AuditSeq}; ALTER TABLE {t.Schema}.audit_log ENABLE TRIGGER audit_log_append_only;"))
        {
            await cut.ExecuteNonQueryAsync(Ct);
        }

        var finding = Assert.Single(await fx.Pg.Migrator.VerifyAuditChainAsync(t.Schema, Ct));
        Assert.Equal($"{t.Schema}#head", finding.Subject);
    }

    [Fact]
    public async Task A_line_of_another_tenant_inside_the_schema_is_reported()
    {
        var t = await FreshTenantAsync("foreign");
        await using (var plant = fx.Pg.Admin.CreateCommand(
            $"INSERT INTO {t.Schema}.audit_log (tenant_id, seq, occurred_at, actor, on_behalf_of, correlation_id, action, entity, entity_id, data, prev_hash, hash) " +
            $"VALUES (gen_random_uuid(), 1, now(), 'x', NULL, 'c', 'a', 'e', '1', '{{}}', repeat('0', 64), repeat('0', 64))"))
        {
            await plant.ExecuteNonQueryAsync(Ct);
        }

        Assert.Contains(await fx.Pg.Migrator.VerifyAuditChainAsync(t.Schema, Ct), f => f.Problem == "line belongs to another tenant");
    }

    [Fact]
    public async Task Concurrent_writes_with_distinct_keys_keep_one_unbroken_chain()
    {
        var t = await FreshTenantAsync("chain");
        var client = await fx.SignedInAsync($"{t.Code}.estr.test");
        var results = await Task.WhenAll(Enumerable.Range(0, 12).Select(i => client.CreatePingAsync($"متوازٍ {i}", Guid.NewGuid().ToString(), Ct)));
        var seqs = results.Select(r => r.AuditSeq).Order().ToList();
        Assert.Equal(Enumerable.Range(0, 12).Select(i => seqs[0] + i), seqs); // twelve distinct, contiguous lines
        Assert.Equal(12, seqs.Distinct().Count());
        Assert.Empty(await fx.Pg.Migrator.VerifyAuditChainAsync(t.Schema, Ct));
    }
}
