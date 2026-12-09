using System.Collections.Concurrent;
using System.Security.Cryptography;
using Estr.Kernel;
using Estr.Persistence;
using Estr.Platform.Access.Application;
using Estr.Platform.Access.Infrastructure;
using Estr.Platform.Audit.Infrastructure;
using Estr.Platform.Identity.Application;
using Estr.Platform.Identity.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace Estr.IntegrationTests;

/// <summary>
/// P0-2 review fixes against the real PostgreSQL: role passwords as SCRAM verifiers (TD-010), migrations without a superuser through the
/// exact bootstrap of deploy/compose/initdb (TD-040), exactly-once outbox dispatch across concurrent dispatchers (SKIP LOCKED), one audit
/// integrity run per tenant at a time (advisory lock), and loop cycles that do not count as alive when every tenant failed.
/// </summary>
public sealed class DeploymentRolesTests(DatabaseFixture fx)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Suffix() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(4));

    private NpgsqlConnectionStringBuilder Server(string database) => new(fx.Pg.AdminConnectionString) { Database = database, Pooling = false };

    private async Task ExecAsync(string sql, string database = "postgres")
    {
        await using var ds = NpgsqlDataSource.Create(Server(database).ConnectionString);
        await using var cmd = ds.CreateCommand(sql);
        await cmd.ExecuteNonQueryAsync(Ct);
    }

    private static async Task<object?> ScalarAsync(string connectionString, string sql)
    {
        await using var ds = NpgsqlDataSource.Create(connectionString);
        await using var cmd = ds.CreateCommand(sql);
        return await cmd.ExecuteScalarAsync(Ct);
    }

    private const int SignInAttempts = 10;

    /// <summary>
    /// A refused sign-in, as the server's own error. On a Windows PostgreSQL server the client sometimes sees the socket reset
    /// ("An existing connection was forcibly closed") before it reads the FATAL the server sent (CI run 46814029464), so a reset
    /// attempt is retried. Every attempt must fail; no attempt may sign in; and the server's error must be seen at least once.
    /// </summary>
    private static async Task<PostgresException> RefusedAsync(string connectionString)
    {
        for (var attempt = 1; ; attempt++)
        {
            var thrown = await Assert.ThrowsAnyAsync<NpgsqlException>(() => ScalarAsync(connectionString, "SELECT 1"));
            if (thrown is PostgresException server)
            {
                return server;
            }

            Assert.True(IsTransportReset(thrown), $"a refused sign-in failed with something other than a server error or a reset: {thrown}");
            Assert.True(attempt < SignInAttempts, $"{SignInAttempts} sign-in attempts were all reset before the server's error was read");

            // Five immediate retries were all reset once on a Windows runner (CI run 46884210638): retry later, not at the same instant.
            await Task.Delay(TimeSpan.FromMilliseconds(100 * attempt), Ct);
        }
    }

    private static bool IsTransportReset(Exception e)
    {
        for (var inner = e.InnerException; inner is not null; inner = inner.InnerException)
        {
            if (inner is IOException or System.Net.Sockets.SocketException)
            {
                return true;
            }
        }

        return false;
    }

    [Fact]
    public async Task The_application_role_is_stored_as_a_scram_verifier_and_signs_in_with_the_password_only()
    {
        var role = "estr_scram_" + Suffix();
        var password = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));
        await using var server = NpgsqlDataSource.Create(Server("postgres").ConnectionString);
        try
        {
            await SchemaMigrator.EnsureApplicationRoleAsync(server, role, password, Ct);
            var stored = (string)(await ScalarAsync(Server("postgres").ConnectionString, $"SELECT rolpassword FROM pg_authid WHERE rolname = '{role}'"))!;
            Assert.True(ScramVerifier.IsVerifier(stored), "pg_authid holds a SCRAM-SHA-256 verifier");
            Assert.DoesNotContain(password, stored, StringComparison.Ordinal);

            var login = new NpgsqlConnectionStringBuilder(Server("postgres").ConnectionString) { Username = role, Password = password };
            Assert.Equal(role, await ScalarAsync(login.ConnectionString, "SELECT current_user"));
            login.Password = password + "x";
            var refused = await RefusedAsync(login.ConnectionString);
            Assert.Equal("28P01", refused.SqlState);   // invalid_password

            // Re-keying (the ALTER path of a second `apply`) replaces the verifier with a new salt and the new password works.
            var next = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));
            await SchemaMigrator.EnsureApplicationRoleAsync(server, role, next, Ct);
            login.Password = next;
            Assert.Equal(role, await ScalarAsync(login.ConnectionString, "SELECT current_user"));
        }
        finally
        {
            await ExecAsync($"DROP ROLE IF EXISTS {role}");
        }
    }

    [Fact]
    public async Task Migrations_tenants_and_verify_run_as_estr_migrator_without_any_superuser_attribute()
    {
        var s = Suffix();
        var (database, owner, migrator, app) = ("estr_roles_" + s, "estr_owner_" + s, "estr_migrator_" + s, "estr_app_" + s);
        var migratorPassword = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));
        await ExecAsync($"CREATE DATABASE {database}");
        try
        {
            // The very file the postgres init step runs, with this test's names (roles are cluster-wide, so they get a suffix).
            var bootstrap = RolesBootstrapSql(database, ScramVerifier.Create(migratorPassword))
                .Replace("estr_owner", owner, StringComparison.Ordinal).Replace("estr_migrator", migrator, StringComparison.Ordinal);
            await ExecAsync(bootstrap, database);

            var asMigrator = new NpgsqlConnectionStringBuilder(Server(database).ConnectionString) { Username = migrator, Password = migratorPassword, Pooling = true };
            await using var ds = NpgsqlDataSource.Create(asMigrator.ConnectionString);
            await using (var who = ds.CreateCommand("SELECT session_user || '/' || current_user || '/' || (SELECT rolsuper FROM pg_roles WHERE rolname = current_user)"))
            {
                Assert.Equal($"{migrator}/{owner}/False", (string?)await who.ExecuteScalarAsync(Ct), ignoreCase: true);
            }

            var appPassword = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));
            await SchemaMigrator.EnsureApplicationRoleAsync(ds, app, appPassword, Ct);
            var schema = new SchemaMigrator(ds);
            await schema.ApplyAsync(app, TextWriter.Null, Ct);
            var created = await schema.CreateTenantAsync("roles" + s, $"roles{s}.estr.test", "منشأة أدوار", app, TextWriter.Null, Ct);
            await BootstrapAdministratorAsync(ds, created);   // what a deployment does next (create-user, grant-role), also as estr_migrator
            await SchemaMigrator.EnsureApplicationRoleAsync(ds, app, appPassword, Ct);   // the second apply re-keys through ALTER as a non-superuser
            await schema.ApplyAsync(app, TextWriter.Null, Ct);
            Assert.Empty(await schema.VerifyAsync(Ct));

            var owners = await ScalarAsync(Server(database).ConnectionString, $"SELECT string_agg(DISTINCT nspowner::regrole::text, ',') FROM pg_namespace WHERE nspname IN ('platform', 't_roles{s}')");
            Assert.Equal(owner, owners);
            var appLogin = new NpgsqlConnectionStringBuilder(Server(database).ConnectionString) { Username = app, Password = appPassword };
            Assert.Equal(1L, await ScalarAsync(appLogin.ConnectionString, "SELECT count(*) FROM platform.tenants"));
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await ExecAsync($"DROP DATABASE IF EXISTS {database} WITH (FORCE)");
            await ExecAsync($"DROP ROLE IF EXISTS {app}");
            await ExecAsync($"DROP ROLE IF EXISTS {migrator}");
            await ExecAsync($"DROP ROLE IF EXISTS {owner}");
        }
    }

    /// <summary>The Migrator's create-user and grant-role, through the non-superuser data source: the tenant gets its system administrator.</summary>
    private static async Task BootstrapAdministratorAsync(NpgsqlDataSource asMigrator, TenantInfo tenant)
    {
        var tenants = new TenantDirectory(asMigrator);
        var units = new NpgsqlUnitOfWorkFactory(asMigrator, tenants, TimeProvider.System);
        var handler = new CreateUserHandler(units, new NpgsqlIdentityStore(), new Pbkdf2PasswordHasher(10_000), TimeProvider.System, CommonPasswordsFile.Load());
        var context = new IdentityContext(tenant.Id, "system:migrator", "test:create-user");
        await handler.HandleAsync(context, new CreateUser("admin", "مدير النظام", DatabaseFixture.TestPassword), Ct);
        var access = new AccessCommands(units, new NpgsqlAccessStore(), new NpgsqlUserDirectory(), TimeProvider.System);
        Assert.True(await access.BootstrapAsync(new IdentityContext(tenant.Id, "system:migrator", "test:grant-role"), "admin", "system_administrator", Ct));
    }

    /// <summary>deploy/compose/initdb/estr-roles.psql with its two psql variables bound and its meta-commands dropped.</summary>
    private static string RolesBootstrapSql(string database, string verifier)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Estr.sln")))
        {
            dir = dir.Parent;
        }

        var path = Path.Combine(dir?.FullName ?? throw new InvalidOperationException("repository root not found"), "deploy", "compose", "initdb", "estr-roles.psql");
        var lines = File.ReadAllLines(path).Where(l => !l.StartsWith('\\') && !l.StartsWith("--", StringComparison.Ordinal));
        Assert.True(ScramVerifier.IsVerifier(verifier));
        return string.Join('\n', lines)
            .Replace(":'migrator_verifier'", "'" + verifier + "'", StringComparison.Ordinal)
            .Replace(":\"db\"", Identifiers.Quote(database), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Concurrent_dispatchers_deliver_every_outbox_row_exactly_once()
    {
        const int rows = 400;
        var tenant = await fx.Pg.Migrator.CreateTenantAsync("disp" + Suffix(), $"disp{Suffix()}.estr.test", "منشأة الصادر", fx.Pg.AppRole, TextWriter.Null, Ct);
        await using (var insert = fx.Pg.Admin.CreateCommand(
            $"INSERT INTO {Identifiers.Quote(tenant.Schema)}.outbox (id, tenant_id, event_type, schema_version, deduplication_key, payload, occurred_at) " +
            "SELECT gen_random_uuid(), @t, 'test.concurrent', 1, 'k' || g, '{}'::jsonb, now() + g * interval '1 microsecond' FROM generate_series(1, @n) g"))
        {
            insert.Parameters.AddWithValue("t", tenant.Id.Value);
            insert.Parameters.AddWithValue("n", rows);
            Assert.Equal(rows, await insert.ExecuteNonQueryAsync(Ct));
        }

        var deliveries = new ConcurrentBag<(Guid Id, int Dispatcher)>();
        var start = new TaskCompletionSource();
        var dispatchers = Enumerable.Range(1, 4).Select(n => Task.Run(async () =>
        {
            var dispatcher = new OutboxDispatcher(fx.Pg.App, new RecordingSink(deliveries, n), TimeProvider.System);
            await start.Task;
            while (await dispatcher.DispatchOnceAsync(tenant, 7, Ct) > 0)
            {
            }
        }, Ct)).ToList();
        start.SetResult();
        await Task.WhenAll(dispatchers);

        var byId = deliveries.GroupBy(d => d.Id).ToList();
        Assert.Equal(rows, byId.Count);
        Assert.All(byId, g => Assert.Single(g));
        Assert.True(deliveries.Select(d => d.Dispatcher).Distinct().Count() >= 2, "the dispatchers really ran side by side");
        await using var check = fx.Pg.Admin.CreateCommand($"SELECT count(*) FILTER (WHERE dispatched_at IS NULL OR attempts <> 1) FROM {Identifiers.Quote(tenant.Schema)}.outbox");
        Assert.Equal(0L, await check.ExecuteScalarAsync(Ct));
    }

    private sealed class RecordingSink(ConcurrentBag<(Guid, int)> deliveries, int dispatcher) : IOutboxSink
    {
        public async Task DeliverAsync(OutboxMessage message, CancellationToken cancellationToken)
        {
            deliveries.Add((message.Id, dispatcher));
            await Task.Delay(1, cancellationToken);   // hold the batch's row locks long enough for the others to meet them
        }
    }

    [Fact]
    public async Task One_integrity_run_per_tenant_at_a_time_across_processes()
    {
        var services = fx.Api.Services;
        var code = "lock" + Suffix();
        var tenant = await fx.Pg.Migrator.CreateTenantAsync(code, $"{code}.estr.test", "منشأة القفل", fx.Pg.AppRole, TextWriter.Null, Ct);
        var integrity = services.GetRequiredService<AuditIntegrity>();
        // Another process: its own data source, so its own server session.
        await using var otherProcess = NpgsqlDataSource.Create(fx.Pg.AppConnectionString);
        var held = await new AuditRunLock(otherProcess).TryAcquireAsync(tenant, Ct);
        Assert.NotNull(held);
        try
        {
            var busy = await Assert.ThrowsAsync<DomainException>(() => integrity.DailyAsync(tenant, Ct));
            Assert.Equal(AuditIntegrity.BusyCode, busy.Code);
            Assert.Null(await new AuditRunLock(fx.Pg.App).TryAcquireAsync(tenant, Ct));
            Assert.NotNull(await TryAndReleaseAsync(new AuditRunLock(fx.Pg.App), fx.Pg.Shabeel));   // per tenant: another tenant is free

            // The worker counts a run held by someone else as served, not as a failure to retry.
            var worker = new AuditIntegrityWorker(integrity, new TenantDirectory(fx.Pg.App), AuditSchedule(), new NullWorkerPulse(), TimeProvider.System, NullLogger<AuditIntegrityWorker>.Instance);
            var (cycle, failed) = await worker.CycleAsync(new HashSet<string>(StringComparer.Ordinal) { tenant.Code }, Ct);
            Assert.True(cycle.Succeeded);
            Assert.Empty(failed);
        }
        finally
        {
            await held!.DisposeAsync();
        }

        var report = await integrity.DailyAsync(tenant, Ct);   // released: it runs
        Assert.True(report.Ok);
    }

    private static async Task<IAsyncDisposable?> TryAndReleaseAsync(AuditRunLock runLock, TenantInfo tenant)
    {
        var held = await runLock.TryAcquireAsync(tenant, Ct);
        if (held is not null)
        {
            await held.DisposeAsync();
        }

        return held;
    }

    private static AuditSchedule AuditSchedule() => new(TimeSpan.FromHours(24), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(30));

    [Fact]
    public async Task An_outbox_cycle_where_every_tenant_failed_or_the_list_failed_is_not_alive()
    {
        var broken = new NpgsqlConnectionStringBuilder(fx.Pg.AppConnectionString) { Password = "wrong-password-0000000000" }.ConnectionString;
        await using var brokenSource = NpgsqlDataSource.Create(broken);
        var sink = new RecordingSink([], 0);

        var everyTenantFails = new OutboxWorker(new OutboxDispatcher(brokenSource, sink, TimeProvider.System), new TenantDirectory(fx.Pg.App), new NullWorkerPulse(), TimeProvider.System, NullLogger<OutboxWorker>.Instance);
        // Every cycle must fail for every tenant. The wrong password must be seen as the server's refusal for "shabeel" in at least one
        // cycle: on a Windows server a refused sign-in can surface as a socket reset instead (see RefusedAsync), so a cycle may be repeated.
        var serverRefusalSeen = false;
        for (var round = 0; round < SignInAttempts && !serverRefusalSeen; round++)
        {
            var cycle = await everyTenantFails.CycleAsync(Ct);
            Assert.False(cycle.Succeeded);
            Assert.True(cycle.Tenants >= 2);
            Assert.Equal(cycle.Tenants, cycle.Failures.Count);
            var shabeel = Assert.Single(cycle.Failures, f => f.Tenant == "shabeel");
            Assert.Contains(shabeel.Reason, new[] { nameof(PostgresException), nameof(NpgsqlException) });
            serverRefusalSeen = shabeel.Reason == nameof(PostgresException);
            if (!serverRefusalSeen)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(100 * (round + 1)), Ct);
            }
        }

        Assert.True(serverRefusalSeen, $"in {SignInAttempts} cycles the wrong password was never seen as the server's refusal for shabeel");

        var listFails = new OutboxWorker(new OutboxDispatcher(fx.Pg.App, sink, TimeProvider.System), new TenantDirectory(brokenSource), new NullWorkerPulse(), TimeProvider.System, NullLogger<OutboxWorker>.Instance);
        var none = await listFails.CycleAsync(Ct);
        Assert.False(none.Succeeded);
        Assert.Equal("*", Assert.Single(none.Failures).Tenant);
    }
}
