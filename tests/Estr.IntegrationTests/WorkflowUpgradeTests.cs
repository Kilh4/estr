using System.Net;
using Estr.Persistence;
using Estr.Testing;
using Npgsql;
using static Estr.IntegrationTests.ApiCalls;

namespace Estr.IntegrationTests;

public sealed class WorkflowUpgradeTests(DatabaseFixture fx)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_amountless_memo_can_be_fully_approved()
    {
        var tenant = await NewTenantAsync(fx, "memo");
        using var admin = await fx.AdminHttpAsync(Host(tenant));
        var root = (await SendAsync(admin, HttpMethod.Get, "v1/organization/tree")).Body.GetProperty("root").GetProperty("id").GetGuid();
        using var approver = await fx.UserHttpAsync(Host(tenant), "reviewer");
        await fx.BootstrapRoleAsync(Host(tenant), "reviewer", "approver");
        var route = await SendAsync(admin, HttpMethod.Post, "v1/workflow/routes", new
        {
            documentType = "workflow.general_request", scopeUnitId = root, name = "مسار المذكرات",
            steps = new[] { new { name = "المراجعة", roleCode = "approver", minAmount = "0" } },
        });
        Assert.Equal(HttpStatusCode.Created, route.Status);
        var sent = await SendAsync(admin, HttpMethod.Post, "v1/workflow/general-requests", new { unitId = root, subject = "مذكرة" });
        Assert.Equal(HttpStatusCode.Created, sent.Status);
        var id = sent.Body.GetProperty("approval").GetProperty("request").GetProperty("id").GetGuid();
        var decision = await SendAsync(approver, HttpMethod.Post, $"v1/workflow/requests/{id}/decisions", new { decision = "approve", step = 1 });
        Assert.Equal(HttpStatusCode.OK, decision.Status);
        Assert.Equal("approved", decision.Body.GetProperty("request").GetProperty("status").GetString());
        Assert.Equal("0.00", decision.Body.GetProperty("approvedAmount").GetString());
        Assert.Equal("0.00", decision.Body.GetProperty("steps")[0].GetProperty("approvedAmount").GetString());
        Assert.Empty(await fx.Pg.Migrator.VerifyInvariantsAsync(tenant.Schema, Ct));
    }

    [Fact]
    public async Task An_upgrade_preserves_decided_rows_and_recognizes_both_released_and_repaired_scripts()
    {
        // ApplyAsync migrates every registered tenant, so isolate this fixture from concurrent API tests.
        await using var db = await PostgresFixture.CreateAsync(Ct);
        await InstallReleasedTenantAsync(db, "legacy", 9);
        await InstallReleasedTenantAsync(db, "original", 10);
        await using (var seed = db.Admin.CreateCommand(
            """
            SET search_path TO t_legacy;
            INSERT INTO approval_routes (tenant_id, id, document_type, scope_unit_id, name, created_at, created_by)
                SELECT tenant_id, gen_random_uuid(), 'workflow.general_request', id, 'route', now(), 'user:test' FROM org_units;
            INSERT INTO approval_route_versions (tenant_id, route_id, version, effective_from, created_at, created_by)
                SELECT tenant_id, id, 1, now(), now(), 'user:test' FROM approval_routes;
            INSERT INTO approval_route_steps (tenant_id, route_id, version, step_no, name, role_code)
                SELECT tenant_id, id, 1, 1, 'review', 'approver' FROM approval_routes;
            INSERT INTO approval_requests (tenant_id, id, document_type, document_id, document_ref, unit_id, amount,
                requested_by, requested_at, route_id, route_version, status, decided_at)
                SELECT tenant_id, gen_random_uuid(), document_type, gen_random_uuid(), 'memo', scope_unit_id,
                    amounts.value, gen_random_uuid(), now(), id, 1, 'approved', now()
                FROM approval_routes CROSS JOIN (VALUES (0), (123.45)) AS amounts(value);
            INSERT INTO approval_request_steps (tenant_id, request_id, step_no, name, role_code, min_amount, status, acted_by, acted_at)
                SELECT tenant_id, id, 1, 'review', 'approver', 0, 'approved', gen_random_uuid(), now() FROM approval_requests;
            """))
        {
            await seed.ExecuteNonQueryAsync(Ct);
        }

        await db.Migrator.ApplyAsync(db.AppRole, TextWriter.Null, Ct);
        await db.Migrator.ApplyAsync(db.AppRole, TextWriter.Null, Ct);
        // These offline fixtures have no bootstrap admin. Check both migration checksums and the workflow invariants.
        Assert.DoesNotContain(await db.Migrator.VerifyAsync(Ct), f => f.Area is "migration" or "invariant workflow.sql");
        await using (var guard = db.Admin.CreateCommand(
            """
            SELECT count(*) FROM pg_trigger
            WHERE tgrelid IN ('t_legacy.approval_requests'::regclass, 't_legacy.approval_request_steps'::regclass)
              AND tgname IN ('approval_requests_guard', 'approval_request_steps_guard') AND tgenabled = 'O'
            """))
        {
            Assert.Equal(2L, await guard.ExecuteScalarAsync(Ct));
        }

        await using (var check = db.Admin.CreateCommand(
            """
            SELECT pg_get_constraintdef(oid) FROM pg_constraint WHERE
              conrelid = 't_original.approval_request_steps'::regclass AND conname = 'approval_request_steps_approved_amount_check'
            """))
        {
            Assert.Contains(">=", Assert.IsType<string>(await check.ExecuteScalarAsync(Ct)), StringComparison.Ordinal);
        }

        await using var amounts = db.Admin.CreateCommand(
            """
            SELECT q.amount, q.approved_amount, s.approved_amount
            FROM t_legacy.approval_requests q JOIN t_legacy.approval_request_steps s ON s.request_id = q.id
            WHERE q.status = 'approved' AND s.status = 'approved' ORDER BY q.amount
            """);
        await using var results = await amounts.ExecuteReaderAsync(Ct);
        foreach (var amount in new[] { 0m, 123.45m })
        {
            Assert.True(await results.ReadAsync(Ct));
            Assert.Equal((amount, amount, amount), (results.GetDecimal(0), results.GetDecimal(1), results.GetDecimal(2)));
        }

        Assert.False(await results.ReadAsync(Ct));
    }

    [Fact]
    public async Task An_unknown_checksum_or_a_checksum_from_the_other_0010_is_refused()
    {
        await using var db = await PostgresFixture.CreateAsync(Ct);
        var original = SchemaMigrator.Scripts("tenant").Single(s => s.Version == 10);
        foreach (var checksum in new[] { new string('0', 64), original.Checksum })
        {
            // This tenant records the repaired file name. Even the genuine checksum of the old file is wrong here.
            await using var change = db.Admin.CreateCommand("UPDATE t_shabeel.schema_migrations SET checksum = @c WHERE version = 10");
            change.Parameters.AddWithValue("c", checksum);
            Assert.Equal(1, await change.ExecuteNonQueryAsync(Ct));
            var findings = await db.Migrator.VerifyAsync(Ct);
            Assert.Contains(findings, f => f.Area == "migration" && f.Subject == "t_shabeel:0010_workflow_return_partial_upgrade.sql");
            var failure = await Assert.ThrowsAsync<InvalidOperationException>(() => db.Migrator.ApplyAsync(db.AppRole, TextWriter.Null, Ct));
            Assert.Contains("0010_workflow_return_partial_upgrade.sql was edited after it ran", failure.Message, StringComparison.Ordinal);
        }
    }

    private static async Task InstallReleasedTenantAsync(PostgresFixture db, string code, int through)
    {
        var schema = Identifiers.Quote("t_" + code);
        await using var connection = await db.Admin.OpenConnectionAsync(Ct);
        await using var tx = await connection.BeginTransactionAsync(Ct);
        await using (var create = new NpgsqlCommand($"""
            INSERT INTO platform.tenants (id, code, host, schema_name, display_name)
                VALUES (@id, @code, @code || '.estr.test', 't_' || @code, @code);
            CREATE SCHEMA {schema};
            SET LOCAL search_path TO {schema};
            SELECT set_config('app.tenant_id', @id::text, true), set_config('app.user_id', 'system', true);
            CREATE TABLE schema_migrations (version integer PRIMARY KEY, name text NOT NULL, checksum char(64) NOT NULL,
                applied_at timestamptz NOT NULL DEFAULT now());
            """, connection, tx))
        {
            create.Parameters.AddWithValue("id", Guid.NewGuid());
            create.Parameters.AddWithValue("code", code);
            await create.ExecuteNonQueryAsync(Ct);
        }

        foreach (var script in SchemaMigrator.Scripts("tenant").Where(s => s.Version <= through))
        {
            await using var ddl = new NpgsqlCommand(script.Sql, connection, tx);
            await ddl.ExecuteNonQueryAsync(Ct);
            await using var record = new NpgsqlCommand("INSERT INTO schema_migrations (version, name, checksum) VALUES (@v, @n, @c)", connection, tx);
            record.Parameters.AddWithValue("v", script.Version);
            record.Parameters.AddWithValue("n", script.Name);
            record.Parameters.AddWithValue("c", script.Checksum);
            await record.ExecuteNonQueryAsync(Ct);
        }

        await using var head = new NpgsqlCommand(
            "INSERT INTO audit_chain_head (tenant_id, last_seq, last_hash) VALUES (current_setting('app.tenant_id')::uuid, 0, @genesis)", connection, tx);
        head.Parameters.AddWithValue("genesis", AuditChain.Genesis);
        await head.ExecuteNonQueryAsync(Ct);
        await tx.CommitAsync(Ct);
    }
}
