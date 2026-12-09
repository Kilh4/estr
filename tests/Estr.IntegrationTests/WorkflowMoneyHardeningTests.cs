using System.Diagnostics;
using Estr.Persistence;
using Estr.Testing;
using Npgsql;

namespace Estr.IntegrationTests;

/// <summary>
/// The migrator on a live database and migration 0013 (docs/business-rules/money.md BR-MNY05), on a real PostgreSQL:
/// W1 an amount 0012 cannot widen is named by its preflight and nothing changes; W2 verify of a schema with pending migrations
/// reports "invariants not run" instead of crashing; W3 a held table lock fails the migration fast; 0013 refuses what the
/// columns used to round and what is not at the currency's scale, and keeps a step in its request's currency.
/// </summary>
public sealed class WorkflowMoneyHardeningTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>The newest tenant migration: "applied to the end" means through 0013 and whatever came after it.</summary>
    private static int Latest => SchemaMigrator.Scripts("tenant")[^1].Version;

    [Fact]
    public async Task W1_an_amount_of_ten_to_the_fifteen_stops_0012_by_name_and_the_schema_stays_at_0010_unchanged()
    {
        await using var db = await PostgresFixture.CreateAsync(Ct);
        await TenantAtVersion.InstallAsync(db, "big", 10, Ct);
        await SeedAsync(db, "t_big", requestAmount: "1000000000000000.00", withSteps: false);
        var requestId = await ScalarAsync<Guid>(db, "SELECT id FROM t_big.approval_requests");

        // Why the preflight exists: the released 0012 itself fails on this row with 22003, naming neither table nor column.
        var raw = await Assert.ThrowsAsync<PostgresException>(() => RunScriptsInRolledBackTxAsync(db, "t_big", 11, 12));
        Assert.Equal(PostgresErrorCodes.NumericValueOutOfRange, raw.SqlState);

        var preflight = await db.Migrator.PreflightAsync(TextWriter.Null, Ct);
        var named = Assert.Single(preflight, f => f.Subject.StartsWith("t_big:", StringComparison.Ordinal));
        Assert.Equal(("preflight", "t_big:0012_workflow_money_scale4.sql"), (named.Area, named.Subject));
        Assert.Equal($"approval_requests.amount {requestId} = 1000000000000000.00", named.Problem);

        var log = new StringWriter();
        var failure = await Assert.ThrowsAsync<MigrationFailedException>(() => db.Migrator.ApplyAsync(db.AppRole, log, Ct));
        Assert.Equal(("t_big", "0012_workflow_money_scale4.sql", "preflight"), (failure.Schema, failure.Migration, failure.SqlState));
        Assert.Equal(new PreflightOffender("approval_requests", "amount", requestId.ToString(), "1000000000000000.00"), Assert.Single(failure.Offenders));
        Assert.Contains("الجدول approval_requests العمود amount", failure.OperatorMessage, StringComparison.Ordinal);
        Assert.Contains("لم يتغير شيء", failure.OperatorMessage, StringComparison.Ordinal);
        Assert.Contains($"approval_requests.amount {requestId} = 1000000000000000.00", failure.TechnicalDetail, StringComparison.Ordinal);

        // Atomic: 0011 ran in the same rolled-back transaction, so neither it nor 0012 is recorded or visible, and nothing claimed it was.
        Assert.Equal(10, await TenantAtVersion.VersionAsync(db, "big", Ct));
        Assert.Equal("numeric(18,2)", await ScalarAsync<string>(db, "SELECT format_type(atttypid, atttypmod) FROM pg_attribute WHERE attrelid = 't_big.approval_requests'::regclass AND attname = 'amount'"));
        Assert.Equal(0L, await ScalarAsync<long>(db, "SELECT count(*) FROM pg_attribute WHERE attrelid = 't_big.approval_requests'::regclass AND attname = 'currency'"));
        Assert.Equal("1000000000000000.00", await ScalarAsync<string>(db, "SELECT amount::text FROM t_big.approval_requests"));
        Assert.DoesNotContain("t_big: applied", log.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task W2_verify_of_a_schema_without_0012_reports_invariants_not_run_instead_of_failing_on_a_missing_column()
    {
        await using var db = await PostgresFixture.CreateAsync(Ct);
        await TenantAtVersion.InstallAsync(db, "old", 11, Ct);
        await SeedAsync(db, "t_old", requestAmount: "10.00");

        var findings = await db.Migrator.VerifyAsync(Ct);
        Assert.Contains(findings, f => f is { Area: "migration", Subject: "t_old:0012_workflow_money_scale4.sql", Problem: "not applied" });
        Assert.Contains(findings, f => f is { Area: "migration", Subject: "t_old:0013_workflow_money_currency_scale.sql", Problem: "not applied" });
        var notRun = Assert.Single(findings, f => f.Area == "invariant" && f.Subject == "t_old");
        Assert.StartsWith("invariants not run: migrations pending", notRun.Problem, StringComparison.Ordinal);
        Assert.Contains("0012_workflow_money_scale4.sql (not applied)", notRun.Problem, StringComparison.Ordinal);
        Assert.Equal([notRun], await db.Migrator.VerifyInvariantsAsync("t_old", Ct));

        // The migrated tenants of the same database are still checked: their migrations match and their workflow invariants ran clean.
        Assert.DoesNotContain(findings, f => (f.Subject.StartsWith("t_shabeel", StringComparison.Ordinal) || f.Subject.StartsWith("t_other", StringComparison.Ordinal))
            && (f.Area is "migration" or "invariant" or "invariant workflow.sql"));
    }

    [Fact]
    public async Task W3_a_table_lock_held_by_a_busy_service_fails_the_migration_fast_and_it_succeeds_once_released()
    {
        await using var db = await PostgresFixture.CreateAsync(Ct);
        await TenantAtVersion.InstallAsync(db, "busy", 12, Ct);
        await SeedAsync(db, "t_busy", requestAmount: "10.00", withCurrency: true);
        var migrator = new SchemaMigrator(db.Admin, MigratorOptions.FromSeconds("1"));

        await using (var api = await db.Admin.OpenConnectionAsync(Ct))
        await using (var reading = await api.BeginTransactionAsync(Ct))
        {
            // An open read of the API: ACCESS SHARE, which every ALTER TABLE of 0013 has to wait for.
            await using (var hold = new NpgsqlCommand("LOCK TABLE t_busy.approval_request_steps, t_busy.approval_requests IN ACCESS SHARE MODE", api, reading))
            {
                await hold.ExecuteNonQueryAsync(Ct);
            }

            var clock = Stopwatch.StartNew();
            var failure = await Assert.ThrowsAsync<MigrationFailedException>(() => migrator.ApplyAsync(db.AppRole, TextWriter.Null, Ct));
            clock.Stop();
            Assert.Equal((PostgresErrorCodes.LockNotAvailable, "t_busy", "0013_workflow_money_currency_scale.sql"), (failure.SqlState, failure.Schema, failure.Migration));
            Assert.Contains("--lock-timeout", failure.OperatorMessage, StringComparison.Ordinal);
            Assert.Contains("أكثر من 1 ثانية", failure.OperatorMessage, StringComparison.Ordinal);
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(30), $"took {clock.Elapsed}");
            Assert.Equal(12, await TenantAtVersion.VersionAsync(db, "busy", Ct));
        }

        await migrator.ApplyAsync(db.AppRole, TextWriter.Null, Ct);
        Assert.Equal(Latest, await TenantAtVersion.VersionAsync(db, "busy", Ct));
    }

    [Fact]
    public void W3_the_lock_timeout_is_whole_seconds_with_a_default_and_a_typo_never_means_wait_forever()
    {
        Assert.Equal(TimeSpan.FromSeconds(5), MigratorOptions.Default.LockTimeout);
        Assert.Equal(TimeSpan.FromSeconds(30), MigratorOptions.FromSeconds("30").LockTimeout);
        foreach (var bad in new[] { "0", "-1", "3601", "5s", "1.5", " 5", string.Empty })
        {
            Assert.Throws<ArgumentException>(() => MigratorOptions.FromSeconds(bad));
        }
    }

    [Fact]
    public async Task A_fresh_database_applies_0001_to_0013_and_verifies_clean()
    {
        await using var db = await PostgresFixture.CreateAsync(Ct);
        var tenant = SchemaMigrator.Scripts("tenant");
        Assert.Contains(tenant, s => s.Version == 13);
        Assert.Equal(Enumerable.Range(1, tenant.Count), tenant.Select(s => s.Version)); // no gap: every later migration applies too
        foreach (var code in new[] { "shabeel", "other" })
        {
            Assert.Equal(Latest, await TenantAtVersion.VersionAsync(db, code, Ct));
        }

        // As an operator bootstraps a tenant with Estr.Migrator create-user and grant-role; then verify is ok, with no finding at all.
        foreach (var registered in new[] { db.Shabeel, db.Other })
        {
            await BootstrapAdministratorAsync(db, registered);
        }

        Assert.Empty(await db.Migrator.VerifyAsync(Ct));
        Assert.Empty(await db.Migrator.PreflightAsync(TextWriter.Null, Ct));
        Assert.Equal("money_amount", await ScalarAsync<string>(db, "SELECT domain_name FROM information_schema.columns WHERE table_schema = 't_shabeel' AND table_name = 'approval_requests' AND column_name = 'amount'"));
    }

    [Fact]
    public async Task Rows_written_at_two_decimals_before_0013_keep_their_values_and_every_amount_column_becomes_money_amount()
    {
        await using var db = await PostgresFixture.CreateAsync(Ct);
        await TenantAtVersion.InstallAsync(db, "keep", 12, Ct);
        await SeedAsync(db, "t_keep", requestAmount: "123.45", withCurrency: true);
        var before = await ScalarAsync<string>(db, AmountsDigestSql("t_keep"));

        await db.Migrator.ApplyAsync(db.AppRole, TextWriter.Null, Ct);

        Assert.Equal(Latest, await TenantAtVersion.VersionAsync(db, "keep", Ct));
        Assert.Equal(before, await ScalarAsync<string>(db, AmountsDigestSql("t_keep")));
        Assert.Equal(8L, await ScalarAsync<long>(db, "SELECT count(*) FROM information_schema.columns WHERE table_schema = 't_keep' AND domain_name = 'money_amount'"));
        Assert.Equal(1L, await ScalarAsync<long>(db, "SELECT count(*) FROM pg_trigger WHERE tgrelid = 't_keep.approval_request_steps'::regclass AND tgname = 'approval_step_zero_amount' AND tgenabled = 'O'"));
        // This raw-installed tenant has no bootstrap administrator (access.sql says so); its migrations and workflow invariants are clean.
        Assert.DoesNotContain(await db.Migrator.VerifyAsync(Ct), f => f.Subject.StartsWith("t_keep", StringComparison.Ordinal) && f.Area is "migration" or "invariant" or "invariant workflow.sql");
    }

    [Fact]
    public async Task The_0013_preflight_names_a_third_decimal_written_under_0012_and_0013_does_not_run()
    {
        await using var db = await PostgresFixture.CreateAsync(Ct);
        await TenantAtVersion.InstallAsync(db, "third", 12, Ct);
        await SeedAsync(db, "t_third", requestAmount: "10.005", withCurrency: true);
        var id = await ScalarAsync<Guid>(db, "SELECT id FROM t_third.approval_requests");

        var failure = await Assert.ThrowsAsync<MigrationFailedException>(() => db.Migrator.ApplyAsync(db.AppRole, TextWriter.Null, Ct));
        Assert.Equal(("t_third", "0013_workflow_money_currency_scale.sql", "preflight"), (failure.Schema, failure.Migration, failure.SqlState));
        Assert.Contains(new PreflightOffender("approval_requests", "amount", id.ToString(), "10.0050 SAR"), failure.Offenders);
        Assert.Equal(12, await TenantAtVersion.VersionAsync(db, "third", Ct));
        Assert.Contains(await db.Migrator.PreflightAsync(TextWriter.Null, Ct), f => f.Subject == "t_third:0013_workflow_money_currency_scale.sql" && f.Problem == $"approval_requests.amount {id} = 10.0050 SAR");
    }

    [Theory]
    [InlineData("1.00001", "money_amount_scale")]
    [InlineData("1.0001", "general_requests_amount_scale")]
    [InlineData("1.005", "general_requests_amount_scale")]
    [InlineData("1000000000000000", "money_amount_range")]
    [InlineData("-1000000000000000", "money_amount_range")]
    [InlineData("'NaN'", "money_amount_range")]
    [InlineData("'Infinity'", "money_amount_range")]
    public async Task After_0013_the_database_refuses_what_it_used_to_round_and_what_is_beyond_the_currency(string amount, string constraint)
    {
        await using var db = await PostgresFixture.CreateAsync(Ct);
        var refused = await Assert.ThrowsAsync<PostgresException>(() => ExecAsync(db, GeneralRequestSql(amount, "SAR")));
        Assert.Equal((PostgresErrorCodes.CheckViolation, constraint), (refused.SqlState, refused.ConstraintName));
        Assert.Equal(0L, await ScalarAsync<long>(db, "SELECT count(*) FROM t_shabeel.general_requests"));
    }

    [Fact]
    public async Task After_0013_an_unknown_currency_is_refused_and_two_decimals_round_trip_exactly()
    {
        await using var db = await PostgresFixture.CreateAsync(Ct);
        var usd = await Assert.ThrowsAsync<PostgresException>(() => ExecAsync(db, GeneralRequestSql("1.00", "USD")));
        Assert.Equal((PostgresErrorCodes.CheckViolation, "general_requests_amount_scale"), (usd.SqlState, usd.ConstraintName));

        await ExecAsync(db, GeneralRequestSql("999999999999999.99", "SAR"));
        await ExecAsync(db, GeneralRequestSql("1500.5", "SAR"));
        Assert.Equal([1500.5m, 999999999999999.99m], await DecimalsAsync(db, "SELECT amount FROM t_shabeel.general_requests ORDER BY amount"));
        Assert.True(await ScalarAsync<bool>(db, "SELECT t_shabeel.amount_at_currency_scale(NULL, 'SAR') AND NOT t_shabeel.amount_at_currency_scale(1, 'XXX') AND t_shabeel.currency_scale('SAR') = 2"));
    }

    [Fact]
    public async Task After_0013_a_request_step_in_another_currency_than_its_request_is_refused_by_a_foreign_key()
    {
        await using var db = await PostgresFixture.CreateAsync(Ct);
        await SeedAsync(db, "t_shabeel", requestAmount: "10.00", withCurrency: true, withSteps: false);
        const string step = """
            INSERT INTO t_shabeel.approval_request_steps (tenant_id, request_id, step_no, name, role_code, min_amount, max_amount, currency, status)
                SELECT tenant_id, id, 1, 'review', 'approver', 0, NULL, '{0}', 'pending' FROM t_shabeel.approval_requests
            """;

        // With SAR the only currency, a USD step is already refused by its scale check.
        var unknown = await Assert.ThrowsAsync<PostgresException>(() => ExecAsync(db, step.Replace("{0}", "USD", StringComparison.Ordinal)));
        Assert.Equal((PostgresErrorCodes.CheckViolation, "approval_request_steps_min_amount_scale"), (unknown.SqlState, unknown.ConstraintName));

        // The day a second currency is added (a new currency_scale), the foreign key is what keeps a step in its request's currency.
        await using (var connection = await db.Admin.OpenConnectionAsync(Ct))
        await using (var tx = await connection.BeginTransactionAsync(Ct))
        {
            await using (var widen = new NpgsqlCommand("CREATE OR REPLACE FUNCTION t_shabeel.currency_scale(code char(3)) RETURNS integer LANGUAGE sql IMMUTABLE STRICT PARALLEL SAFE RETURN CASE code WHEN 'SAR' THEN 2 WHEN 'USD' THEN 2 END", connection, tx))
            {
                await widen.ExecuteNonQueryAsync(Ct);
            }

            await using var usd = new NpgsqlCommand(step.Replace("{0}", "USD", StringComparison.Ordinal), connection, tx);
            var fk = await Assert.ThrowsAsync<PostgresException>(() => usd.ExecuteNonQueryAsync(Ct));
            Assert.Equal((PostgresErrorCodes.ForeignKeyViolation, "approval_request_steps_request_currency"), (fk.SqlState, fk.ConstraintName));
        }

        await ExecAsync(db, step.Replace("{0}", "SAR", StringComparison.Ordinal));
        Assert.Equal(1L, await ScalarAsync<long>(db, "SELECT count(*) FROM t_shabeel.approval_request_steps WHERE max_amount IS NULL AND currency = 'SAR'"));
        Assert.Equal(2, await ScalarAsync<int>(db, "SELECT t_shabeel.currency_scale('SAR')"));
        Assert.Null(await NullableScalarAsync(db, "SELECT t_shabeel.currency_scale('USD')"));
    }

    /// <summary>What Estr.Migrator create-user and grant-role do (Program.cs), with the same handlers and production hashing.</summary>
    private static async Task BootstrapAdministratorAsync(PostgresFixture db, TenantInfo tenant)
    {
        var tenants = new TenantDirectory(db.Admin);
        var factory = new NpgsqlUnitOfWorkFactory(db.Admin, tenants, TimeProvider.System);
        var create = new Estr.Platform.Identity.Application.CreateUserHandler(factory, new Estr.Platform.Identity.Infrastructure.NpgsqlIdentityStore(),
            new Estr.Platform.Identity.Infrastructure.Pbkdf2PasswordHasher(Estr.Platform.Identity.Infrastructure.Pbkdf2PasswordHasher.ProductionIterations),
            TimeProvider.System, Estr.Platform.Identity.Infrastructure.CommonPasswordsFile.Load());
        var context = new Estr.Platform.Identity.Application.IdentityContext(tenant.Id, "system:migrator", "migrator:create-user");
        await create.HandleAsync(context, new Estr.Platform.Identity.Application.CreateUser("admin", "مدير النظام", Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16))), Ct);
        var access = new Estr.Platform.Access.Application.AccessCommands(factory, new Estr.Platform.Access.Infrastructure.NpgsqlAccessStore(),
            new Estr.Platform.Identity.Infrastructure.NpgsqlUserDirectory(), TimeProvider.System);
        Assert.True(await access.BootstrapAsync(new Estr.Platform.Identity.Application.IdentityContext(tenant.Id, "system:migrator", "migrator:grant-role"), "admin", "system_administrator", Ct));
    }

    private static string GeneralRequestSql(string amount, string currency) =>
        $"INSERT INTO t_shabeel.general_requests (tenant_id, id, unit_id, subject, amount, currency, created_by, created_at) SELECT tenant_id, gen_random_uuid(), id, 'amount', {amount}, '{currency}', gen_random_uuid(), now() FROM t_shabeel.org_units WHERE parent_id IS NULL";

    private static string AmountsDigestSql(string schema) =>
        $"""
        SELECT string_agg(v, '|' ORDER BY v) FROM (
            SELECT min_amount::text || '/' || coalesce(max_amount::text, '-') AS v FROM {schema}.approval_route_steps
            UNION ALL SELECT amount::text || '/' || coalesce(approved_amount::text, '-') FROM {schema}.approval_requests
            UNION ALL SELECT min_amount::text || '/' || coalesce(max_amount::text, '-') || '/' || coalesce(approved_amount::text, '-') FROM {schema}.approval_request_steps
            UNION ALL SELECT amount::text FROM {schema}.general_requests) x
        """;

    /// <summary>A route with one step, one approved request with its approved step, and one general request, written as raw rows.</summary>
    private static Task SeedAsync(PostgresFixture db, string schema, string requestAmount, bool withCurrency = false, bool withSteps = true)
    {
        var cur = withCurrency ? ", currency" : string.Empty;
        var sar = withCurrency ? ", 'SAR'" : string.Empty;
        var steps = withSteps
            ? $"""
              INSERT INTO approval_request_steps (tenant_id, request_id, step_no, name, role_code, min_amount, max_amount, status, acted_by, acted_at, approved_amount{cur})
                  SELECT tenant_id, id, 1, 'review', 'approver', 0, NULL, 'approved', gen_random_uuid(), now(), amount{sar} FROM approval_requests;
              """
            : string.Empty;
        return ExecAsync(db,
            $"""
            SET search_path TO {schema};
            INSERT INTO approval_routes (tenant_id, id, document_type, scope_unit_id, name, created_at, created_by)
                SELECT tenant_id, gen_random_uuid(), 'workflow.general_request', id, 'route', now(), 'user:test' FROM org_units WHERE parent_id IS NULL;
            INSERT INTO approval_route_versions (tenant_id, route_id, version, effective_from, created_at, created_by)
                SELECT tenant_id, id, 1, now(), now(), 'user:test' FROM approval_routes;
            INSERT INTO approval_route_steps (tenant_id, route_id, version, step_no, name, role_code, min_amount, max_amount{cur})
                SELECT tenant_id, id, 1, 1, 'review', 'approver', 0, NULL{sar} FROM approval_routes;
            INSERT INTO approval_requests (tenant_id, id, document_type, document_id, document_ref, unit_id, amount, requested_by, requested_at,
                route_id, route_version, status, decided_at, approved_amount{cur})
                SELECT tenant_id, gen_random_uuid(), document_type, gen_random_uuid(), 'memo', scope_unit_id, {requestAmount}, gen_random_uuid(), now(),
                    id, 1, '{(withSteps ? "approved" : "pending")}', {(withSteps ? "now()" : "NULL")}, {(withSteps ? requestAmount : "NULL")}{sar} FROM approval_routes;
            {steps}
            INSERT INTO general_requests (tenant_id, id, unit_id, subject, amount, created_by, created_at{cur})
                SELECT tenant_id, gen_random_uuid(), id, 'memo', 99.99, gen_random_uuid(), now(){sar} FROM org_units WHERE parent_id IS NULL;
            RESET search_path;
            """);
    }

    private static async Task RunScriptsInRolledBackTxAsync(PostgresFixture db, string schema, int from, int through)
    {
        await using var connection = await db.Admin.OpenConnectionAsync(Ct);
        await using var tx = await connection.BeginTransactionAsync(Ct);
        await using (var path = new NpgsqlCommand($"SET LOCAL search_path TO {schema}", connection, tx))
        {
            await path.ExecuteNonQueryAsync(Ct);
        }

        foreach (var script in SchemaMigrator.Scripts("tenant").Where(s => s.Version >= from && s.Version <= through))
        {
            await using var cmd = new NpgsqlCommand(script.Sql, connection, tx);
            await cmd.ExecuteNonQueryAsync(Ct);
        }
    }

    private static async Task ExecAsync(PostgresFixture db, string sql)
    {
        await using var cmd = db.Admin.CreateCommand(sql);
        await cmd.ExecuteNonQueryAsync(Ct);
    }

    private static async Task<T> ScalarAsync<T>(PostgresFixture db, string sql)
    {
        await using var cmd = db.Admin.CreateCommand(sql);
        return Assert.IsType<T>(await cmd.ExecuteScalarAsync(Ct));
    }

    private static async Task<object?> NullableScalarAsync(PostgresFixture db, string sql)
    {
        await using var cmd = db.Admin.CreateCommand(sql);
        var value = await cmd.ExecuteScalarAsync(Ct);
        return value is DBNull ? null : value;
    }

    private static async Task<List<decimal>> DecimalsAsync(PostgresFixture db, string sql)
    {
        await using var cmd = db.Admin.CreateCommand(sql);
        await using var r = await cmd.ExecuteReaderAsync(Ct);
        var list = new List<decimal>();
        while (await r.ReadAsync(Ct))
        {
            list.Add(r.GetDecimal(0));
        }

        return list;
    }
}
