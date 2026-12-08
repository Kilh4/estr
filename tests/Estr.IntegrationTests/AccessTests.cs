using System.Net;
using System.Net.Http.Headers;
using Estr.ApiClient;
using Estr.Persistence;
using Estr.Testing;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using static Estr.IntegrationTests.ApiCalls;

namespace Estr.IntegrationTests;

/// <summary>Slice 10: access by job and by place, no escalation, and the second wall in PostgreSQL (docs/business-rules/access.md).</summary>
public sealed class AccessTests(DatabaseFixture fx)
{
    private static readonly string[] SiteStructure = ["organization.structure.manage", "access.grants.view"];
    private static readonly string[] GrantsViewOnly = ["access.grants.view"];
    private static readonly string[] UnknownPermission = ["payroll.salary.approve"];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed record World(TenantInfo Tenant, HttpClient Admin, Guid Root, Guid Project, Guid Directorate);

    /// <summary>A tenant of its own: head office, directorate DIR-E, project P-1 under the head office, and its administrator.</summary>
    private async Task<World> WorldAsync()
    {
        var t = await NewTenantAsync(fx, "acc");
        var admin = await fx.AdminHttpAsync(Host(t));
        var root = (await SendAsync(admin, HttpMethod.Get, "v1/organization/tree")).Body.GetProperty("root").GetProperty("id").GetGuid();
        var project = (await SendAsync(admin, HttpMethod.Post, "v1/organization/units", new { code = "P-1", name = "مشروع 1", kind = "project", parentId = root })).Id;
        var directorate = (await SendAsync(admin, HttpMethod.Post, "v1/organization/units", new { code = "DIR-E", name = "الشرقية", kind = "directorate", parentId = root })).Id;
        return new World(t, admin, root, project, directorate);
    }

    private static Task<ApiAnswer> PostGrantAsync(HttpClient by, string username, string role, Guid unit, DateTime? validTo = null) =>
        SendAsync(by, HttpMethod.Post, "v1/access/assignments", new { username, roleCode = role, unitId = unit, validTo });

    /// <summary>Grants, creating the grantee first when missing.</summary>
    private async Task<ApiAnswer> GrantAsync(World w, HttpClient by, string username, string role, Guid unit, DateTime? validTo = null)
    {
        await fx.EnsureUserAsync(Host(w.Tenant), username, DatabaseFixture.TestPassword);
        return await PostGrantAsync(by, username, role, unit, validTo);
    }

    private static Task<ApiAnswer> DepartmentAsync(HttpClient by, string code, Guid parent) =>
        SendAsync(by, HttpMethod.Post, "v1/organization/units", new { code, name = "إدارة " + code, kind = "department", parentId = parent, functionCode = "procurement" });

    [Fact]
    public async Task A_new_tenant_has_the_catalog_the_system_roles_and_its_administrator()
    {
        var w = await WorldAsync();
        var permissions = (await SendAsync(w.Admin, HttpMethod.Get, "v1/access/permissions")).Body.GetProperty("permissions").EnumerateArray().ToList();
        Assert.Equal(13, permissions.Count);
        Assert.Equal("company", permissions.Single(p => p.GetProperty("code").GetString() == "organization.legal_entity.manage").GetProperty("scope").GetString());

        var roles = (await SendAsync(w.Admin, HttpMethod.Get, "v1/access/roles")).Body.GetProperty("roles").EnumerateArray().ToList();
        Assert.Equal(["access_manager", "approver", "auditor", "reference_data_manager", "requester", "structure_manager", "system_administrator", "workflow_administrator"], roles.Select(r => r.GetProperty("code").GetString()));
        Assert.All(roles, r => Assert.True(r.GetProperty("isSystem").GetBoolean()));
        Assert.Equal(13, roles.Single(r => r.GetProperty("code").GetString() == "system_administrator").GetProperty("permissions").GetArrayLength());

        var me = (await SendAsync(w.Admin, HttpMethod.Get, "v1/access/me")).Body;
        var mine = Assert.Single(me.GetProperty("assignments").EnumerateArray());
        Assert.Equal("system_administrator", mine.GetProperty("roleCode").GetString());
        Assert.Equal("HQ", mine.GetProperty("unitCode").GetString());
        Assert.Empty(await fx.Pg.Migrator.VerifyInvariantsAsync(w.Tenant.Schema, Ct));
    }

    [Fact]
    public async Task A_role_over_a_project_reaches_the_project_and_below_but_not_beside_or_above()
    {
        var w = await WorldAsync();
        Assert.Equal(HttpStatusCode.Created, (await GrantAsync(w, w.Admin, "pmx", "structure_manager", w.Project)).Status);
        using var pm = await fx.UserHttpAsync(Host(w.Tenant), "pmx");

        var inside = await DepartmentAsync(pm, "P-1-PRC", w.Project);
        Assert.Equal(HttpStatusCode.Created, inside.Status);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(pm, HttpMethod.Post, $"v1/organization/units/{inside.Id}/close")).Status);

        var above = await DepartmentAsync(pm, "HQ-PRC", w.Root);
        Assert.Equal(HttpStatusCode.Forbidden, above.Status);
        Assert.Equal("access.denied", above.Code);
        Assert.Contains("HQ", above.Body.GetProperty("detail").GetString(), StringComparison.Ordinal);

        // Moving the project needs the permission over the new parent too.
        var move = await SendAsync(pm, HttpMethod.Post, $"v1/organization/units/{w.Project}/move", new { newParentId = w.Directorate });
        Assert.Equal("access.denied", move.Code);
        Assert.Equal("access.denied", (await DepartmentAsync(pm, "DIR-E-PRC", w.Directorate)).Code);
    }

    [Fact]
    public async Task Coverage_follows_the_tree_so_a_project_moved_under_a_directorate_comes_into_its_reach()
    {
        var w = await WorldAsync();
        await GrantAsync(w, w.Admin, "dmx", "structure_manager", w.Directorate);
        using var dm = await fx.UserHttpAsync(Host(w.Tenant), "dmx");
        Assert.Equal("access.denied", (await DepartmentAsync(dm, "P-1-A", w.Project)).Code);

        Assert.Equal(HttpStatusCode.OK, (await SendAsync(w.Admin, HttpMethod.Post, $"v1/organization/units/{w.Project}/move", new { newParentId = w.Directorate })).Status);
        Assert.Equal(HttpStatusCode.Created, (await DepartmentAsync(dm, "P-1-A", w.Project)).Status);
    }

    [Fact]
    public async Task Nobody_grants_more_than_they_hold_nor_outside_their_place_nor_to_themselves()
    {
        var w = await WorldAsync();
        await GrantAsync(w, w.Admin, "pmx", "access_manager", w.Project);
        using var pm = await fx.UserHttpAsync(Host(w.Tenant), "pmx");
        await fx.EnsureUserAsync(Host(w.Tenant), "engx", DatabaseFixture.TestPassword);

        // He manages grants in P-1, but holds no structure permission there: he cannot hand it out.
        var escalation = await GrantAsync(w, pm, "engx", "structure_manager", w.Project);
        Assert.Equal(HttpStatusCode.Forbidden, escalation.Status);
        Assert.Equal("access.escalation", escalation.Code);
        Assert.Contains("organization.structure.manage", escalation.Body.GetProperty("detail").GetString(), StringComparison.Ordinal);

        // What he holds he may share, in his project only.
        Assert.Equal(HttpStatusCode.Created, (await GrantAsync(w, pm, "engx", "access_manager", w.Project)).Status);
        Assert.Equal("access.denied", (await GrantAsync(w, pm, "engx", "access_manager", w.Root)).Code);
        Assert.Equal("access.denied", (await GrantAsync(w, pm, "engx", "access_manager", w.Directorate)).Code);

        Assert.Equal("access.self_grant", (await GrantAsync(w, pm, "pmx", "access_manager", w.Project)).Code);
        Assert.Equal("access.self_grant", (await GrantAsync(w, w.Admin, "sysadmin", "access_manager", w.Project)).Code);
        Assert.Equal("access.company_role_below_head_office", (await GrantAsync(w, w.Admin, "engx", "system_administrator", w.Project)).Code);
        Assert.Equal("access.already_granted", (await GrantAsync(w, w.Admin, "engx", "access_manager", w.Project)).Code);
        Assert.Equal("access.user_not_found", (await PostGrantAsync(w.Admin, "nobodyx", "access_manager", w.Project)).Code);
        Assert.Equal("access.role_not_found", (await GrantAsync(w, w.Admin, "engx", "emperor", w.Project)).Code);
        Assert.Equal("access.valid_to_past", (await GrantAsync(w, w.Admin, "engx", "structure_manager", w.Project, TimeProvider.System.GetUtcNow().UtcDateTime.AddMinutes(-1))).Code);
        Assert.Empty(await fx.Pg.Migrator.VerifyInvariantsAsync(w.Tenant.Schema, Ct));
    }

    [Fact]
    public async Task A_user_without_any_role_is_stopped_at_the_door()
    {
        var w = await WorldAsync();
        using var clerk = await fx.UserHttpAsync(Host(w.Tenant), "clerkx");
        var denied = await GrantAsync(w, clerk, "sysadmin", "access_manager", w.Project);
        Assert.Equal(HttpStatusCode.Forbidden, denied.Status);
        Assert.Equal("access.denied", denied.Code);
        Assert.Equal("access.grants.manage", denied.Body.GetProperty("permission").GetString());
        Assert.Equal("access.denied", (await SendAsync(clerk, HttpMethod.Get, $"v1/access/units/{w.Project}/assignments")).Code);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(clerk, HttpMethod.Get, "v1/organization/tree")).Status);
        Assert.Empty((await SendAsync(clerk, HttpMethod.Get, "v1/access/me")).Body.GetProperty("permissions").EnumerateArray());
    }

    [Fact]
    public async Task Revoking_takes_effect_at_once_and_keeps_the_history()
    {
        var w = await WorldAsync();
        var granted = await GrantAsync(w, w.Admin, "pmx", "structure_manager", w.Project);
        using var pm = await fx.UserHttpAsync(Host(w.Tenant), "pmx");
        Assert.Equal(HttpStatusCode.Created, (await DepartmentAsync(pm, "P-1-A", w.Project)).Status);

        var revoked = await SendAsync(w.Admin, HttpMethod.Post, $"v1/access/assignments/{granted.Id}/revoke");
        Assert.Equal(HttpStatusCode.OK, revoked.Status);
        Assert.Equal("access.denied", (await DepartmentAsync(pm, "P-1-B", w.Project)).Code);
        Assert.Equal("access.already_revoked", (await SendAsync(w.Admin, HttpMethod.Post, $"v1/access/assignments/{granted.Id}/revoke")).Code);

        var live = (await SendAsync(w.Admin, HttpMethod.Get, $"v1/access/units/{w.Project}/assignments")).Body.GetProperty("assignments");
        Assert.Empty(live.EnumerateArray());
        var history = (await SendAsync(w.Admin, HttpMethod.Get, $"v1/access/units/{w.Project}/assignments?history=true")).Body.GetProperty("assignments");
        var row = Assert.Single(history.EnumerateArray());
        Assert.False(row.GetProperty("live").GetBoolean());
        Assert.StartsWith("user:", row.GetProperty("revokedBy").GetString(), StringComparison.Ordinal);

        await using var audit = fx.Pg.Admin.CreateCommand($"SELECT count(*) FROM {w.Tenant.Schema}.audit_log WHERE action IN ('access.role.grant', 'access.role.revoke') AND entity_id = @id");
        audit.Parameters.AddWithValue("id", granted.Id.ToString());
        Assert.Equal(2L, await audit.ExecuteScalarAsync(Ct));
        Assert.Empty(await fx.Pg.Migrator.VerifyAuditChainAsync(w.Tenant.Schema, Ct));
    }

    [Fact]
    public async Task One_cannot_revoke_a_grant_one_could_not_have_made_and_the_last_administrator_stays()
    {
        var w = await WorldAsync();
        await GrantAsync(w, w.Admin, "pmx", "access_manager", w.Project);
        var structure = await GrantAsync(w, w.Admin, "engx", "structure_manager", w.Project);
        using var pm = await fx.UserHttpAsync(Host(w.Tenant), "pmx");
        Assert.Equal("access.escalation", (await SendAsync(pm, HttpMethod.Post, $"v1/access/assignments/{structure.Id}/revoke")).Code);

        var mine = (await SendAsync(w.Admin, HttpMethod.Get, "v1/access/me")).Body.GetProperty("assignments")[0].GetProperty("id").GetGuid();
        Assert.Equal("access.last_administrator", (await SendAsync(w.Admin, HttpMethod.Post, $"v1/access/assignments/{mine}/revoke")).Code);

        // With a second administrator in place, the first may step down.
        Assert.Equal(HttpStatusCode.Created, (await GrantAsync(w, w.Admin, "admin2x", "system_administrator", w.Root)).Status);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(w.Admin, HttpMethod.Post, $"v1/access/assignments/{mine}/revoke")).Status);
        Assert.Empty(await fx.Pg.Migrator.VerifyInvariantsAsync(w.Tenant.Schema, Ct));
    }

    [Fact]
    public async Task New_roles_are_built_only_from_permissions_their_creator_holds_company_wide()
    {
        var w = await WorldAsync();
        var created = await SendAsync(w.Admin, HttpMethod.Post, "v1/access/roles", new { code = "site_structure", name = "هيكل الموقع", permissions = SiteStructure });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        Assert.Equal("access.role_code_taken", (await SendAsync(w.Admin, HttpMethod.Post, "v1/access/roles", new { code = "site_structure", name = "مكرر", permissions = GrantsViewOnly })).Code);
        Assert.Equal("access.permission_unknown", (await SendAsync(w.Admin, HttpMethod.Post, "v1/access/roles", new { code = "bad_role", name = "سيئ", permissions = UnknownPermission })).Code);
        Assert.Equal("access.role_empty", (await SendAsync(w.Admin, HttpMethod.Post, "v1/access/roles", new { code = "empty_role", name = "فارغ", permissions = Array.Empty<string>() })).Code);

        Assert.Equal(HttpStatusCode.Created, (await GrantAsync(w, w.Admin, "pmx", "site_structure", w.Project)).Status);
        using var pm = await fx.UserHttpAsync(Host(w.Tenant), "pmx");
        Assert.Equal(HttpStatusCode.Created, (await DepartmentAsync(pm, "P-1-S", w.Project)).Status);
        Assert.Equal("access.denied", (await SendAsync(pm, HttpMethod.Post, "v1/access/roles", new { code = "mine", name = "لي", permissions = GrantsViewOnly })).Code);

        await using var edit = fx.Pg.Admin.CreateCommand($"DELETE FROM {w.Tenant.Schema}.role_permissions WHERE role_code = 'site_structure'");
        var ex = await Assert.ThrowsAsync<PostgresException>(() => edit.ExecuteNonQueryAsync(Ct));
        Assert.Contains("append-only", ex.MessageText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Moving_needs_the_permission_over_the_old_parent_too_and_legal_entities_need_the_company_permission()
    {
        var w = await WorldAsync();
        var west = (await SendAsync(w.Admin, HttpMethod.Post, "v1/organization/units", new { code = "DIR-W", name = "الغربية", kind = "directorate", parentId = w.Root })).Id;
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(w.Admin, HttpMethod.Post, $"v1/organization/units/{w.Project}/move", new { newParentId = west })).Status);
        await GrantAsync(w, w.Admin, "movx", "structure_manager", w.Project);
        await GrantAsync(w, w.Admin, "movx", "structure_manager", w.Directorate);
        using var mover = await fx.UserHttpAsync(Host(w.Tenant), "movx");

        // He holds the project and the target directorate, not the directorate the project sits in now.
        var move = await SendAsync(mover, HttpMethod.Post, $"v1/organization/units/{w.Project}/move", new { newParentId = w.Directorate });
        Assert.Equal("access.denied", move.Code);
        Assert.Contains("DIR-W", move.Body.GetProperty("detail").GetString(), StringComparison.Ordinal);

        var entity = (await SendAsync(w.Admin, HttpMethod.Post, "v1/organization/legal-entities", new { code = "JV-9", name = "تحالف" })).Id;
        Assert.Equal("access.denied", (await SendAsync(mover, HttpMethod.Put, $"v1/organization/units/{w.Project}/legal-entity", new { legalEntityId = entity })).Code);
        Assert.Equal("access.denied", (await SendAsync(mover, HttpMethod.Post, "v1/organization/units", new { code = "P-1-J", name = "فرعي", kind = "department", parentId = w.Project, functionCode = "finance", legalEntityId = entity })).Code);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(w.Admin, HttpMethod.Put, $"v1/organization/units/{w.Project}/legal-entity", new { legalEntityId = entity })).Status);
        Assert.Equal("organization.unit_not_found", (await SendAsync(w.Admin, HttpMethod.Post, $"v1/organization/units/{Guid.NewGuid()}/close")).Code);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(w.Admin, HttpMethod.Post, $"v1/organization/units/{Guid.NewGuid()}/close")).Status);
    }

    [Fact]
    public async Task A_temporary_administrator_does_not_keep_the_company_managed()
    {
        var w = await WorldAsync();
        var until = TimeProvider.System.GetUtcNow().AddDays(1);
        Assert.Equal(HttpStatusCode.Created, (await GrantAsync(w, w.Admin, "tempx", "system_administrator", w.Root, until.UtcDateTime)).Status);
        var mine = (await SendAsync(w.Admin, HttpMethod.Get, "v1/access/me")).Body.GetProperty("assignments")[0].GetProperty("id").GetGuid();
        Assert.Equal("access.last_administrator", (await SendAsync(w.Admin, HttpMethod.Post, $"v1/access/assignments/{mine}/revoke")).Code);
    }

    /// <summary>AC-2 (owner, 2026-12-09): a temporary right to grant hands out temporary roles only, ending with it or before.</summary>
    [Fact]
    public async Task A_temporary_grantor_grants_only_roles_that_end_with_their_right_or_before()
    {
        var w = await WorldAsync();
        var until = TimeProvider.System.GetUtcNow().UtcDateTime.Date.AddDays(3); // whole seconds: the database keeps microseconds
        await GrantAsync(w, w.Admin, "tmpgx", "access_manager", w.Project, until);
        using var temp = await fx.UserHttpAsync(Host(w.Tenant), "tmpgx");
        await fx.EnsureUserAsync(Host(w.Tenant), "engx", DatabaseFixture.TestPassword);

        var permanent = await GrantAsync(w, temp, "engx", "access_manager", w.Project);
        Assert.Equal("access.grant_outlives_grantor", permanent.Code);
        Assert.Equal(HttpStatusCode.Forbidden, permanent.Status);
        Assert.Equal("access.grant_outlives_grantor", (await GrantAsync(w, temp, "engx", "access_manager", w.Project, until.AddMinutes(1))).Code);
        Assert.Equal(HttpStatusCode.Created, (await GrantAsync(w, temp, "engx", "access_manager", w.Project, until)).Status);

        // A permanent right to grant alongside the temporary one lifts the limit.
        await GrantAsync(w, w.Admin, "tmpgx", "access_manager", w.Root);
        Assert.Equal(HttpStatusCode.Created, (await GrantAsync(w, temp, "eng2x", "access_manager", w.Project)).Status);
        Assert.Empty(await fx.Pg.Migrator.VerifyInvariantsAsync(w.Tenant.Schema, Ct));
    }

    [Fact]
    public async Task Out_of_place_and_foreign_assignments_answer_404_and_nobody_learns_who_exists_without_the_right()
    {
        var w = await WorldAsync();
        var other = await WorldAsync();
        await GrantAsync(w, w.Admin, "pmx", "access_manager", w.Project);
        var atDirectorate = await GrantAsync(w, w.Admin, "dirx", "structure_manager", w.Directorate);
        var foreign = await GrantAsync(other, other.Admin, "farx", "structure_manager", other.Project);
        using var pm = await fx.UserHttpAsync(Host(w.Tenant), "pmx");

        var outside = await SendAsync(pm, HttpMethod.Post, $"v1/access/assignments/{atDirectorate.Id}/revoke");
        Assert.Equal(HttpStatusCode.NotFound, outside.Status);
        Assert.Equal("access.assignment_not_found", outside.Code);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(w.Admin, HttpMethod.Post, $"v1/access/assignments/{foreign.Id}/revoke")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(w.Admin, HttpMethod.Get, $"v1/access/units/{other.Project}/assignments")).Status);

        // Granting where he has no say is refused before the name is looked up, so an unknown name and a known one look alike.
        Assert.Equal("access.denied", (await PostGrantAsync(pm, "nobodyx", "access_manager", w.Directorate)).Code);
        Assert.Equal("access.denied", (await PostGrantAsync(pm, "dirx", "access_manager", w.Directorate)).Code);
        Assert.Equal("access.user_not_found", (await PostGrantAsync(pm, "nobodyx", "access_manager", w.Project)).Code);
    }

    [Fact]
    public async Task A_repeated_grant_answers_once_and_another_user_cannot_replay_someone_elses_key()
    {
        var w = await WorldAsync();
        await GrantAsync(w, w.Admin, "pmx", "access_manager", w.Project);
        await fx.EnsureUserAsync(Host(w.Tenant), "engx", DatabaseFixture.TestPassword);
        var key = Guid.NewGuid().ToString();
        var body = new { username = "engx", roleCode = "structure_manager", unitId = w.Project };
        var first = await SendAsync(w.Admin, HttpMethod.Post, "v1/access/assignments", body, key);
        var again = await SendAsync(w.Admin, HttpMethod.Post, "v1/access/assignments", body, key);
        Assert.Equal(HttpStatusCode.Created, first.Status);
        Assert.True(again.Replayed);
        Assert.Equal(first.Id, again.Id);

        using var pm = await fx.UserHttpAsync(Host(w.Tenant), "pmx");
        Assert.Equal("idempotency.key_reused", (await SendAsync(pm, HttpMethod.Post, "v1/access/assignments", body, key)).Code);
    }

    [Fact]
    public async Task An_auditor_reads_and_checks_but_cannot_grant_revoke_or_define_roles()
    {
        var w = await WorldAsync();
        var granted = await GrantAsync(w, w.Admin, "audx", "auditor", w.Root);
        Assert.Equal(HttpStatusCode.Created, granted.Status);
        using var auditor = await fx.UserHttpAsync(Host(w.Tenant), "audx");
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(auditor, HttpMethod.Get, $"v1/access/units/{w.Root}/assignments")).Status);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(auditor, HttpMethod.Post, "v1/audit/integrity/checks")).Status);
        Assert.Equal("access.denied", (await GrantAsync(w, auditor, "engx", "structure_manager", w.Project)).Code);
        Assert.Equal("access.denied", (await SendAsync(auditor, HttpMethod.Post, $"v1/access/assignments/{granted.Id}/revoke")).Code);
        Assert.Equal("access.denied", (await SendAsync(auditor, HttpMethod.Post, "v1/access/roles", new { code = "aud_copy", name = "نسخة", permissions = GrantsViewOnly })).Code);
    }

    [Fact]
    public async Task A_temporary_role_ends_by_itself()
    {
        var t = await NewTenantAsync(fx, "exp");
        var host = Host(t);
        var clock = new MutableTimeProvider(TimeProvider.System.GetUtcNow());
        await using var api = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            DatabaseFixture.ConfigureHermetic(b, fx.Pg.AppConnectionString);
            b.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(clock));
        });
        HttpClient Http() => api.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri($"http://{host}/") });
        async Task<HttpClient> SignedIn(string name)
        {
            await fx.EnsureUserAsync(host, name, DatabaseFixture.TestPassword, api.Services);
            var client = new EstrApiClient(Http());
            await client.SignInAsync(name, DatabaseFixture.TestPassword, Ct);
            var http = Http();
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", client.DeviceToken);
            return http;
        }

        await fx.EnsureUserAsync(host, "bossx", DatabaseFixture.TestPassword, api.Services);
        await fx.BootstrapRoleAsync(host, "bossx", "system_administrator", api.Services);
        using var boss = await SignedIn("bossx");
        var root = (await SendAsync(boss, HttpMethod.Get, "v1/organization/tree")).Body.GetProperty("root").GetProperty("id").GetGuid();
        var project = (await SendAsync(boss, HttpMethod.Post, "v1/organization/units", new { code = "P-T", name = "مؤقت", kind = "project", parentId = root })).Id;
        await fx.EnsureUserAsync(host, "relieverx", DatabaseFixture.TestPassword, api.Services);
        var grant = await PostGrantAsync(boss, "relieverx", "structure_manager", project, clock.GetUtcNow().UtcDateTime.AddHours(4));
        Assert.Equal(HttpStatusCode.Created, grant.Status);
        using var reliever = await SignedIn("relieverx");
        Assert.Equal(HttpStatusCode.Created, (await DepartmentAsync(reliever, "P-T-A", project)).Status);

        clock.Advance(TimeSpan.FromHours(5));
        using var later = await SignedIn("relieverx");
        Assert.Equal("access.denied", (await DepartmentAsync(later, "P-T-B", project)).Code);
        // An ended grant may be given again (the boss signs in again: five idle hours ended his session too).
        using var bossAgain = await SignedIn("bossx");
        Assert.Equal(HttpStatusCode.Created, (await PostGrantAsync(bossAgain, "relieverx", "structure_manager", project)).Status);
    }

    [Fact]
    public async Task The_database_hides_rows_of_places_the_user_does_not_cover()
    {
        var w = await WorldAsync();
        await GrantAsync(w, w.Admin, "pmx", "structure_manager", w.Project);
        await fx.EnsureUserAsync(Host(w.Tenant), "pmx", DatabaseFixture.TestPassword);
        var pmId = await UserIdAsync(w.Tenant, "pmx");

        // A table like every future document table: a unit_id and a restrictive unit_scope policy over its view permission.
        var s = w.Tenant.Schema;
        await ExecAsync($"""
            CREATE TABLE {s}.scoped_docs (id int PRIMARY KEY, tenant_id uuid NOT NULL, unit_id uuid NOT NULL, note text NOT NULL);
            ALTER TABLE {s}.scoped_docs ENABLE ROW LEVEL SECURITY;
            ALTER TABLE {s}.scoped_docs FORCE ROW LEVEL SECURITY;
            CREATE POLICY tenant_isolation ON {s}.scoped_docs USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);
            GRANT SELECT ON {s}.scoped_docs TO {fx.Pg.AppRole};
            INSERT INTO {s}.scoped_docs VALUES (1, '{w.Tenant.Id}', '{w.Project}', 'في المشروع'), (2, '{w.Tenant.Id}', '{w.Directorate}', 'في المديرية'), (3, '{w.Tenant.Id}', '{w.Root}', 'في المركز');
            """);
        var gap = await fx.Pg.Migrator.VerifyInvariantsAsync(s, Ct);
        Assert.Contains(gap, f => f.Subject.EndsWith("table scoped_docs", StringComparison.Ordinal) && f.Problem.Contains("unit_scope", StringComparison.Ordinal));

        await ExecAsync($"CREATE POLICY unit_scope ON {s}.scoped_docs AS RESTRICTIVE USING ({s}.unit_visible('organization.structure.manage', unit_id));");
        Assert.DoesNotContain(await fx.Pg.Migrator.VerifyInvariantsAsync(s, Ct), f => f.Subject.EndsWith("table scoped_docs", StringComparison.Ordinal));

        Assert.Equal([1], await VisibleAsync(w.Tenant, pmId.ToString()));
        Assert.Equal([1, 2, 3], await VisibleAsync(w.Tenant, "system"));
        Assert.Empty(await VisibleAsync(w.Tenant, string.Empty));
        Assert.Empty(await VisibleAsync(w.Tenant, Guid.NewGuid().ToString()));
        Assert.Equal([1, 2, 3], await VisibleAsync(w.Tenant, (await UserIdAsync(w.Tenant, "sysadmin")).ToString()));
    }

    private async Task ExecAsync(string sql)
    {
        await using var cmd = fx.Pg.Admin.CreateCommand(sql);
        await cmd.ExecuteNonQueryAsync(Ct);
    }

    private async Task<Guid> UserIdAsync(TenantInfo t, string username)
    {
        await using var cmd = fx.Pg.Admin.CreateCommand($"SELECT id FROM {t.Schema}.users WHERE username = @u");
        cmd.Parameters.AddWithValue("u", username);
        return (Guid)(await cmd.ExecuteScalarAsync(Ct))!;
    }

    /// <summary>Ids of scoped_docs the application role sees with the given app.user_id, the way a unit of work sets it.</summary>
    private async Task<List<int>> VisibleAsync(TenantInfo t, string user)
    {
        await using var conn = await fx.Pg.App.OpenConnectionAsync(Ct);
        await using var tx = await conn.BeginTransactionAsync(Ct);
        await using (var set = new NpgsqlCommand("SELECT set_config('search_path', @s, true), set_config('app.tenant_id', @t, true), set_config('app.user_id', @u, true)", conn, tx))
        {
            set.Parameters.AddWithValue("s", Identifiers.Quote(t.Schema));
            set.Parameters.AddWithValue("t", t.Id.ToString());
            set.Parameters.AddWithValue("u", user);
            await set.ExecuteNonQueryAsync(Ct);
        }

        await using var read = new NpgsqlCommand("SELECT id FROM scoped_docs ORDER BY id", conn, tx);
        await using var r = await read.ExecuteReaderAsync(Ct);
        var ids = new List<int>();
        while (await r.ReadAsync(Ct))
        {
            ids.Add(r.GetInt32(0));
        }

        return ids;
    }
}
