using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Estr.Persistence;

namespace Estr.IntegrationTests;

/// <summary>
/// Slice 9, the company structure on its three axes (docs/business-rules/organization.md). Each test works in a tenant of
/// its own, so the trees do not meet and the shared tenants' outbox is left alone.
/// </summary>
public sealed class OrganizationTests(DatabaseFixture fx)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed record Answer(HttpStatusCode Status, JsonElement Body, bool Replayed)
    {
        public string? Code => Body.ValueKind == JsonValueKind.Object && Body.TryGetProperty("code", out var c) ? c.GetString() : null;

        public Guid Id => Body.GetProperty("id").GetGuid();
    }

    private async Task<TenantInfo> NewTenantAsync()
    {
        var code = "org" + Guid.NewGuid().ToString("N")[..10];
        return await fx.Pg.Migrator.CreateTenantAsync(code, $"{code}.estr.test", "منشأة الهيكل " + code, fx.Pg.AppRole, TextWriter.Null, Ct);
    }

    private static string Host(TenantInfo t) => $"{t.Code}.estr.test";

    private static async Task<Answer> SendAsync(HttpClient http, HttpMethod method, string path, object? body = null, string? key = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        if (method != HttpMethod.Get)
        {
            request.Headers.Add("Idempotency-Key", key ?? Guid.NewGuid().ToString());
        }

        using var response = await http.SendAsync(request, Ct);
        var text = await response.Content.ReadAsStringAsync(Ct);
        var json = text.Length == 0 ? default : JsonSerializer.Deserialize<JsonElement>(text);
        return new Answer(response.StatusCode, json, response.Headers.Contains("Idempotent-Replayed"));
    }

    private static async Task<JsonElement> TreeAsync(HttpClient http)
    {
        var answer = await SendAsync(http, HttpMethod.Get, "v1/organization/tree");
        Assert.Equal(HttpStatusCode.OK, answer.Status);
        return answer.Body;
    }

    private static Guid RootId(JsonElement tree) => tree.GetProperty("root").GetProperty("id").GetGuid();

    private static async Task<Guid> UnitAsync(HttpClient admin, string code, string kind, Guid parent, string? function = null)
    {
        var a = await SendAsync(admin, HttpMethod.Post, "v1/organization/units", new { code, name = "وحدة " + code, kind, parentId = parent, functionCode = function });
        Assert.True(a.Status == HttpStatusCode.Created, $"create {code}: {a.Status} {a.Body}");
        return a.Id;
    }

    private static async Task<Guid> EntityAsync(HttpClient admin, string code, string? vat = null)
    {
        var a = await SendAsync(admin, HttpMethod.Post, "v1/organization/legal-entities", vat is null
            ? new { code, name = "كيان " + code }
            : (object)new { code, name = "كيان " + code, vatNumber = vat, street = "طريق الملك عبدالعزيز", buildingNumber = "1234", additionalNumber = "5678", district = "الفناتير", city = "الجبيل", postalCode = "35514" });
        Assert.True(a.Status == HttpStatusCode.Created, $"entity {code}: {a.Status} {a.Body}");
        return a.Id;
    }

    private static JsonElement Find(JsonElement node, string code)
    {
        if (node.GetProperty("code").GetString() == code)
        {
            return node;
        }

        foreach (var child in node.GetProperty("children").EnumerateArray())
        {
            var hit = Find(child, code);
            if (hit.ValueKind != JsonValueKind.Undefined)
            {
                return hit;
            }
        }

        return default;
    }

    [Fact]
    public async Task A_new_tenant_starts_with_a_head_office_the_seven_functions_and_a_warning_to_set_its_entity()
    {
        var t = await NewTenantAsync();
        using var user = await fx.AuthorizedHttpAsync(Host(t));

        var tree = await TreeAsync(user);
        Assert.Equal("HQ", tree.GetProperty("root").GetProperty("code").GetString());
        Assert.Equal("head_office", tree.GetProperty("root").GetProperty("kind").GetString());
        Assert.Equal(1, tree.GetProperty("units").GetInt32());
        Assert.Contains("بلا كيان قانوني", Assert.Single(tree.GetProperty("warnings").EnumerateArray()).GetString(), StringComparison.Ordinal);

        var functions = (await SendAsync(user, HttpMethod.Get, "v1/organization/functions")).Body.GetProperty("functions");
        Assert.Equal(
            ["procurement", "equipment_maintenance", "quantity_surveying", "site_supervision_safety", "human_resources", "finance", "administration"],
            functions.EnumerateArray().Select(f => f.GetProperty("code").GetString()));
    }

    [Fact]
    public async Task Changing_the_structure_needs_a_system_administrator()
    {
        var t = await NewTenantAsync();
        using var user = await fx.AuthorizedHttpAsync(Host(t));
        using var anonymous = fx.Client(Host(t));
        var root = RootId(await TreeAsync(user));
        var body = new { code = "P-1", name = "مشروع", kind = "project", parentId = root };

        var byUser = await SendAsync(user, HttpMethod.Post, "v1/organization/units", body);
        Assert.Equal(HttpStatusCode.Forbidden, byUser.Status);
        Assert.Equal("access.system_admin_only", byUser.Code);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(anonymous, HttpMethod.Post, "v1/organization/units", body)).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(anonymous, HttpMethod.Get, "v1/organization/tree")).Status);

        using var admin = await fx.AdminHttpAsync(Host(t));
        Assert.Equal(HttpStatusCode.Created, (await SendAsync(admin, HttpMethod.Post, "v1/organization/units", body)).Status);
        var me = (await SendAsync(admin, HttpMethod.Get, "v1/identity/me")).Body;
        Assert.True(me.GetProperty("isSystemAdmin").GetBoolean());
    }

    [Fact]
    public async Task Legal_entities_follow_the_vat_and_address_rules_and_codes_are_unique()
    {
        var t = await NewTenantAsync();
        using var admin = await fx.AdminHttpAsync(Host(t));

        var badVat = await SendAsync(admin, HttpMethod.Post, "v1/organization/legal-entities", new { code = "SHB", name = "شبيل", vatNumber = "312345678900004" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, badVat.Status);
        Assert.Equal("organization.vat_invalid", badVat.Code);

        var noAddress = await SendAsync(admin, HttpMethod.Post, "v1/organization/legal-entities", new { code = "SHB", name = "شبيل", vatNumber = "312345678900003" });
        Assert.Equal("organization.address_incomplete", noAddress.Code);

        await EntityAsync(admin, "SHB", "312345678900003");
        var listed = (await SendAsync(admin, HttpMethod.Get, "v1/organization/legal-entities")).Body.GetProperty("legalEntities");
        var shb = Assert.Single(listed.EnumerateArray());
        Assert.Equal("5678", shb.GetProperty("address").GetProperty("additionalNumber").GetString());

        var again = await SendAsync(admin, HttpMethod.Post, "v1/organization/legal-entities", new { code = "shb", name = "مكرر" });
        Assert.Equal("organization.code_taken", again.Code);
    }

    [Fact]
    public async Task Units_act_for_the_nearest_legal_entity_up_the_tree()
    {
        var t = await NewTenantAsync();
        using var admin = await fx.AdminHttpAsync(Host(t));
        var root = RootId(await TreeAsync(admin));
        var shb = await EntityAsync(admin, "SHB", "312345678900003");
        var jv = await EntityAsync(admin, "JV-1");

        Assert.Equal(HttpStatusCode.OK, (await SendAsync(admin, HttpMethod.Put, $"v1/organization/units/{root}/legal-entity", new { legalEntityId = shb })).Status);
        var p = await UnitAsync(admin, "P-101", "project", root);
        await UnitAsync(admin, "P-101-PRC", "department", p, "procurement");

        var tree = await TreeAsync(admin);
        Assert.Empty(tree.GetProperty("warnings").EnumerateArray());
        var dept = Find(tree.GetProperty("root"), "P-101-PRC");
        Assert.Equal("SHB", dept.GetProperty("legalEntity").GetProperty("code").GetString());
        Assert.True(dept.GetProperty("legalEntityInherited").GetBoolean());
        Assert.Equal("المشتريات", dept.GetProperty("functionName").GetString());

        // A joint-venture project issues its own invoices: give it its own entity; what sits under it follows.
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(admin, HttpMethod.Put, $"v1/organization/units/{p}/legal-entity", new { legalEntityId = jv })).Status);
        tree = await TreeAsync(admin);
        Assert.False(Find(tree.GetProperty("root"), "P-101").GetProperty("legalEntityInherited").GetBoolean());
        Assert.Equal("JV-1", Find(tree.GetProperty("root"), "P-101-PRC").GetProperty("legalEntity").GetProperty("code").GetString());

        // Clearing returns the project to the head office's entity; the head office itself cannot be left without one.
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(admin, HttpMethod.Put, $"v1/organization/units/{p}/legal-entity", new { legalEntityId = (Guid?)null })).Status);
        Assert.Equal("SHB", Find((await TreeAsync(admin)).GetProperty("root"), "P-101").GetProperty("legalEntity").GetProperty("code").GetString());
        var clearRoot = await SendAsync(admin, HttpMethod.Put, $"v1/organization/units/{root}/legal-entity", new { legalEntityId = (Guid?)null });
        Assert.Equal("organization.root_needs_legal_entity", clearRoot.Code);
    }

    [Fact]
    public async Task A_directorate_added_later_takes_projects_with_everything_under_them()
    {
        var t = await NewTenantAsync();
        using var admin = await fx.AdminHttpAsync(Host(t));
        var root = RootId(await TreeAsync(admin));
        var p = await UnitAsync(admin, "P-201", "project", root);
        var dept = await UnitAsync(admin, "P-201-EQP", "department", p, "equipment_maintenance");
        var east = await UnitAsync(admin, "DIR-EAST", "directorate", root);

        var moved = await SendAsync(admin, HttpMethod.Post, $"v1/organization/units/{p}/move", new { newParentId = east });
        Assert.Equal(HttpStatusCode.OK, moved.Status);
        Assert.Equal(east, moved.Body.GetProperty("parentId").GetGuid());

        var tree = await TreeAsync(admin);
        var dir = Find(tree.GetProperty("root"), "DIR-EAST");
        Assert.Equal("P-201", Assert.Single(dir.GetProperty("children").EnumerateArray()).GetProperty("code").GetString());
        Assert.Equal("P-201-EQP", Assert.Single(Find(dir, "P-201").GetProperty("children").EnumerateArray()).GetProperty("code").GetString());

        // The closure table now lists the department under the project, the directorate and the head office, in that order.
        await using (var cmd = fx.Pg.Admin.CreateCommand($"SELECT ancestor_id FROM {t.Schema}.org_unit_paths WHERE descendant_id = @d ORDER BY depth"))
        {
            cmd.Parameters.AddWithValue("d", dept);
            var ancestors = new List<Guid>();
            await using var r = await cmd.ExecuteReaderAsync(Ct);
            while (await r.ReadAsync(Ct))
            {
                ancestors.Add(r.GetGuid(0));
            }

            Assert.Equal([dept, p, east, root], ancestors);
        }

        await using (var log = fx.Pg.Admin.CreateCommand($"SELECT from_parent_id, to_parent_id FROM {t.Schema}.org_unit_moves WHERE unit_id = @u"))
        {
            log.Parameters.AddWithValue("u", p);
            await using var r = await log.ExecuteReaderAsync(Ct);
            Assert.True(await r.ReadAsync(Ct));
            Assert.Equal((root, east), (r.GetGuid(0), r.GetGuid(1)));
        }

        await using (var events = fx.Pg.Admin.CreateCommand($"SELECT count(*) FROM {t.Schema}.outbox WHERE event_type = 'organization.unit.moved' AND payload->>'unitId' = @u"))
        {
            events.Parameters.AddWithValue("u", p.ToString());
            Assert.Equal(1L, await events.ExecuteScalarAsync(Ct));
        }

        Assert.Empty(await fx.Pg.Migrator.VerifyInvariantsAsync(t.Schema, Ct));
        Assert.Empty(await fx.Pg.Migrator.VerifyAuditChainAsync(t.Schema, Ct));
    }

    [Fact]
    public async Task Placement_rules_are_enforced_on_create_and_on_move()
    {
        var t = await NewTenantAsync();
        using var admin = await fx.AdminHttpAsync(Host(t));
        var root = RootId(await TreeAsync(admin));
        var p = await UnitAsync(admin, "P-301", "project", root);
        var dept = await UnitAsync(admin, "P-301-FIN", "department", p, "finance");

        async Task<string?> Create(object body) => (await SendAsync(admin, HttpMethod.Post, "v1/organization/units", body)).Code;
        async Task<string?> Move(Guid unit, Guid to) => (await SendAsync(admin, HttpMethod.Post, $"v1/organization/units/{unit}/move", new { newParentId = to })).Code;

        Assert.Equal("organization.parent_kind_invalid", await Create(new { code = "DIR-X", name = "مديرية", kind = "directorate", parentId = p }));
        Assert.Equal("organization.second_head_office", await Create(new { code = "HQ2", name = "مركز آخر", kind = "head_office", parentId = root }));
        Assert.Equal("organization.function_required", await Create(new { code = "D-1", name = "إدارة", kind = "department", parentId = root }));
        Assert.Equal("organization.function_unknown", await Create(new { code = "D-1", name = "إدارة", kind = "department", parentId = root, functionCode = "marketing" }));
        Assert.Equal("organization.function_only_for_departments", await Create(new { code = "P-9", name = "مشروع", kind = "project", parentId = root, functionCode = "finance" }));
        Assert.Equal("organization.kind_invalid", await Create(new { code = "R-1", name = "منطقة", kind = "region", parentId = root }));
        Assert.Equal("organization.parent_required", await Create(new { code = "P-9", name = "مشروع", kind = "project" }));
        Assert.Equal("organization.unit_not_found", await Create(new { code = "P-9", name = "مشروع", kind = "project", parentId = Guid.NewGuid() }));
        Assert.Equal("organization.code_taken", await Create(new { code = "p-301", name = "مكرر", kind = "project", parentId = root }));

        // Under its own department it is a cycle (checked first: the clearer answer); under another department, a kind error.
        Assert.Equal("organization.move_cycle", await Move(p, dept));
        var hqDept = await UnitAsync(admin, "HQ-ADM", "department", root, "administration");
        Assert.Equal("organization.parent_kind_invalid", await Move(p, hqDept));
        Assert.Equal("organization.root_fixed", await Move(root, p));
        Assert.Equal("organization.move_same_parent", await Move(p, root));
        Assert.Equal("organization.move_cycle", await Move(p, p));
        Assert.Empty(await fx.Pg.Migrator.VerifyInvariantsAsync(t.Schema, Ct));
    }

    [Fact]
    public async Task A_unit_closes_only_when_empty_and_then_takes_no_children()
    {
        var t = await NewTenantAsync();
        using var admin = await fx.AdminHttpAsync(Host(t));
        var root = RootId(await TreeAsync(admin));
        var p = await UnitAsync(admin, "P-401", "project", root);
        var dept = await UnitAsync(admin, "P-401-HR", "department", p, "human_resources");

        Assert.Equal("organization.close_has_children", (await SendAsync(admin, HttpMethod.Post, $"v1/organization/units/{p}/close")).Code);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(admin, HttpMethod.Post, $"v1/organization/units/{dept}/close")).Status);
        var closed = await SendAsync(admin, HttpMethod.Post, $"v1/organization/units/{p}/close");
        Assert.Equal("closed", closed.Body.GetProperty("status").GetString());

        Assert.Equal("organization.unit_closed", (await SendAsync(admin, HttpMethod.Post, "v1/organization/units", new { code = "P-401-QS", name = "حصر", kind = "department", parentId = p, functionCode = "quantity_surveying" })).Code);
        Assert.Equal("organization.unit_closed", (await SendAsync(admin, HttpMethod.Post, $"v1/organization/units/{p}/close")).Code);
        Assert.Equal("organization.root_fixed", (await SendAsync(admin, HttpMethod.Post, $"v1/organization/units/{root}/close")).Code);
        Assert.Equal("closed", Find((await TreeAsync(admin)).GetProperty("root"), "P-401").GetProperty("status").GetString());
    }

    [Fact]
    public async Task A_repeated_key_answers_once_and_the_same_key_on_another_unit_is_refused()
    {
        var t = await NewTenantAsync();
        using var admin = await fx.AdminHttpAsync(Host(t));
        var root = RootId(await TreeAsync(admin));
        var p1 = await UnitAsync(admin, "P-501", "project", root);
        var p2 = await UnitAsync(admin, "P-502", "project", root);
        var dir = await UnitAsync(admin, "DIR-W", "directorate", root);
        var key = Guid.NewGuid().ToString();

        var first = await SendAsync(admin, HttpMethod.Post, $"v1/organization/units/{p1}/move", new { newParentId = dir }, key);
        var again = await SendAsync(admin, HttpMethod.Post, $"v1/organization/units/{p1}/move", new { newParentId = dir }, key);
        Assert.Equal(HttpStatusCode.OK, first.Status);
        Assert.False(first.Replayed);
        Assert.True(again.Replayed);
        Assert.Equal(first.Body.GetProperty("auditSeq").GetInt64(), again.Body.GetProperty("auditSeq").GetInt64());

        // Same body, other unit in the route: the route id is part of the request, so this is a different request.
        var other = await SendAsync(admin, HttpMethod.Post, $"v1/organization/units/{p2}/move", new { newParentId = dir }, key);
        Assert.Equal("idempotency.key_reused", other.Code);

        await using var count = fx.Pg.Admin.CreateCommand($"SELECT count(*) FROM {t.Schema}.org_unit_moves");
        Assert.Equal(1L, await count.ExecuteScalarAsync(Ct));
    }

    [Fact]
    public async Task Concurrent_creates_of_one_code_leave_one_unit_and_a_clear_refusal()
    {
        var t = await NewTenantAsync();
        using var admin = await fx.AdminHttpAsync(Host(t));
        var root = RootId(await TreeAsync(admin));

        var answers = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ =>
            SendAsync(admin, HttpMethod.Post, "v1/organization/units", new { code = "P-601", name = "مشروع متزامن", kind = "project", parentId = root })));

        Assert.Single(answers, a => a.Status == HttpStatusCode.Created);
        Assert.All(answers.Where(a => a.Status != HttpStatusCode.Created), a => Assert.Equal("organization.code_taken", a.Code));
        Assert.Equal(2, (await TreeAsync(admin)).GetProperty("units").GetInt32());
        Assert.Empty(await fx.Pg.Migrator.VerifyInvariantsAsync(t.Schema, Ct));
    }

    [Fact]
    public async Task A_tenant_neither_sees_nor_moves_another_tenants_units()
    {
        var a = await NewTenantAsync();
        var b = await NewTenantAsync();
        using var adminA = await fx.AdminHttpAsync(Host(a));
        using var adminB = await fx.AdminHttpAsync(Host(b));
        var rootA = RootId(await TreeAsync(adminA));
        var rootB = RootId(await TreeAsync(adminB));
        var secret = await UnitAsync(adminA, "P-SECRET", "project", rootA);

        Assert.Equal(1, (await TreeAsync(adminB)).GetProperty("units").GetInt32());
        Assert.Equal("organization.unit_not_found", (await SendAsync(adminB, HttpMethod.Post, $"v1/organization/units/{secret}/close")).Code);
        Assert.Equal("organization.unit_not_found", (await SendAsync(adminB, HttpMethod.Post, "v1/organization/units", new { code = "P-X", name = "تسلل", kind = "project", parentId = rootA })).Code);
        Assert.Equal("organization.unit_not_found", (await SendAsync(adminA, HttpMethod.Post, $"v1/organization/units/{secret}/move", new { newParentId = rootB })).Code);
    }

    [Fact]
    public async Task Verify_finds_a_closure_table_that_no_longer_matches_the_parents()
    {
        var t = await NewTenantAsync();
        using var admin = await fx.AdminHttpAsync(Host(t));
        var root = RootId(await TreeAsync(admin));
        var p = await UnitAsync(admin, "P-701", "project", root);
        Assert.Empty(await fx.Pg.Migrator.VerifyInvariantsAsync(t.Schema, Ct));

        await using (var cut = fx.Pg.Admin.CreateCommand($"DELETE FROM {t.Schema}.org_unit_paths WHERE ancestor_id = @r AND descendant_id = @p"))
        {
            cut.Parameters.AddWithValue("r", root);
            cut.Parameters.AddWithValue("p", p);
            await cut.ExecuteNonQueryAsync(Ct);
        }

        var findings = await fx.Pg.Migrator.VerifyInvariantsAsync(t.Schema, Ct);
        var finding = Assert.Single(findings);
        Assert.Equal("invariant organization.sql", finding.Area);
        Assert.Contains(p.ToString(), finding.Subject, StringComparison.Ordinal);
        Assert.Contains("missing path from " + root, finding.Problem, StringComparison.Ordinal);

        await using var mend = fx.Pg.Admin.CreateCommand($"INSERT INTO {t.Schema}.org_unit_paths (tenant_id, ancestor_id, descendant_id, depth) VALUES (@t, @r, @p, 1)");
        mend.Parameters.AddWithValue("t", t.Id.Value);
        mend.Parameters.AddWithValue("r", root);
        mend.Parameters.AddWithValue("p", p);
        await mend.ExecuteNonQueryAsync(Ct);
        Assert.Empty(await fx.Pg.Migrator.VerifyInvariantsAsync(t.Schema, Ct));
    }
}
