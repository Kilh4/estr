using System.Net;
using System.Text.Json;
using Estr.Application;
using Estr.Persistence;
using Estr.Platform.Access.Contracts;
using Estr.Platform.Workflow.Application;
using Estr.Web;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using static Estr.IntegrationTests.ApiCalls;

namespace Estr.IntegrationTests;

/// <summary>Slice 13: the approval engine, batch 1 (docs/business-rules/workflow.md).</summary>
public sealed class WorkflowTests(DatabaseFixture fx)
{
    private const string General = "workflow.general_request";

    private static readonly string[] ReviewerPermissions = ["workflow.tasks.decide", "workflow.requests.view"];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed record World(TenantInfo Tenant, HttpClient Admin, Guid Root, Guid Project, Guid Directorate);

    private async Task<World> WorldAsync()
    {
        var t = await NewTenantAsync(fx, "wf");
        var admin = await fx.AdminHttpAsync(Host(t));
        var root = (await SendAsync(admin, HttpMethod.Get, "v1/organization/tree")).Body.GetProperty("root").GetProperty("id").GetGuid();
        var project = (await SendAsync(admin, HttpMethod.Post, "v1/organization/units", new { code = "P-1", name = "مشروع 1", kind = "project", parentId = root })).Id;
        var directorate = (await SendAsync(admin, HttpMethod.Post, "v1/organization/units", new { code = "DIR-E", name = "الشرقية", kind = "directorate", parentId = root })).Id;
        return new World(t, admin, root, project, directorate);
    }

    private async Task<HttpClient> UserAsync(World w, string username, params (string Role, Guid Unit)[] roles)
    {
        await fx.EnsureUserAsync(Host(w.Tenant), username, DatabaseFixture.TestPassword);
        foreach (var (role, unit) in roles)
        {
            var granted = await SendAsync(w.Admin, HttpMethod.Post, "v1/access/assignments", new { username, roleCode = role, unitId = unit });
            Assert.Equal(HttpStatusCode.Created, granted.Status);
        }

        return await fx.UserHttpAsync(Host(w.Tenant), username);
    }

    private static object Step(string name, string min, string? max = null, string role = "approver") => new { name, roleCode = role, minAmount = min, maxAmount = max };

    private static Task<ApiAnswer> DefineAsync(World w, Guid scope, params object[] steps) =>
        SendAsync(w.Admin, HttpMethod.Post, "v1/workflow/routes", new { documentType = General, scopeUnitId = scope, name = "مسار الطلبات العامة", steps });

    private static Task<ApiAnswer> RequestAsync(HttpClient by, Guid unit, string amount, string subject = "عهدة موقع") =>
        SendAsync(by, HttpMethod.Post, "v1/workflow/general-requests", new { unitId = unit, subject, details = "للموقع", amount });

    private static Task<ApiAnswer> DecideAsync(HttpClient by, Guid request, string decision, string? comment = null, string? key = null) =>
        SendAsync(by, HttpMethod.Post, $"v1/workflow/requests/{request}/decisions", new { decision, comment }, key);

    private static Guid ApprovalId(ApiAnswer a) => a.Body.GetProperty("approval").GetProperty("request").GetProperty("id").GetGuid();

    [Fact]
    public async Task Both_renderers_receive_one_versioned_decision_contract_with_the_deciders_permission()
    {
        const string screen = "v1/screens/workflow.decision";
        var w = await WorldAsync();
        using var guest = fx.Client(Host(w.Tenant));
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(guest, HttpMethod.Get, screen)).Status);
        using var requester = await UserAsync(w, "sender", ("requester", w.Project));
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(requester, HttpMethod.Get, screen)).Status);
        using var approver = await UserAsync(w, "approver", ("approver", w.Project));
        var result = await SendAsync(approver, HttpMethod.Get, screen);
        Assert.Equal(HttpStatusCode.OK, result.Status);
        var definition = result.Body;
        Assert.Equal("workflow.decision", definition.GetProperty("id").GetString());
        Assert.Equal("workflow.tasks.decide", definition.GetProperty("permissions").GetProperty("screen").GetString());
        var fields = definition.GetProperty("header")[0].GetProperty("fields");
        Assert.Equal(["decision", "comment", "approvedAmount"], fields.EnumerateArray().Select(f => f.GetProperty("name").GetString()).ToList());
        Assert.Equal(["approve", "approve_partial", "return", "reject"], fields[0].GetProperty("options").EnumerateArray().Select(o => o.GetProperty("value").GetString()).ToList());
    }

    private static string Status(JsonElement detail) => detail.GetProperty("request").GetProperty("status").GetString()!;

    private static List<string?> StepStates(JsonElement detail) => detail.GetProperty("steps").EnumerateArray().Select(s => s.GetProperty("status").GetString()).ToList();

    private static async Task<List<Guid>> InboxAsync(HttpClient by) =>
        (await SendAsync(by, HttpMethod.Get, "v1/workflow/inbox")).Body.GetProperty("requests").EnumerateArray().Select(r => r.GetProperty("id").GetGuid()).ToList();

    [Fact]
    public async Task A_two_step_route_takes_a_request_from_sending_to_approved_with_separate_people()
    {
        var w = await WorldAsync();
        Assert.Equal(HttpStatusCode.Created, (await DefineAsync(w, w.Root, Step("مدير المشروع", "0"), Step("المدير المالي", "10000"))).Status);
        using var requester = await UserAsync(w, "reqx", ("requester", w.Project), ("approver", w.Project));
        using var manager = await UserAsync(w, "mgrx", ("approver", w.Project));
        using var finance = await UserAsync(w, "finx", ("approver", w.Root));

        var sent = await RequestAsync(requester, w.Project, "25000.00");
        Assert.Equal(HttpStatusCode.Created, sent.Status);
        var id = ApprovalId(sent);
        var approval = sent.Body.GetProperty("approval");
        Assert.Equal(("pending", "25000.00"), (Status(approval), approval.GetProperty("request").GetProperty("amount").GetString()));
        Assert.Equal(["pending", "waiting"], StepStates(approval));
        Assert.Equal(["مستخدم الاختبار finx", "مستخدم الاختبار mgrx"], approval.GetProperty("canDecideNow").EnumerateArray().Select(n => n.GetString()).Order(StringComparer.Ordinal).ToList());

        // The requester holds the step's role, and still never decides his own request.
        Assert.Equal("workflow.self_approval", (await DecideAsync(requester, id, "approve")).Code);
        Assert.DoesNotContain(id, await InboxAsync(requester));

        Assert.Contains(id, await InboxAsync(manager));
        var first = await DecideAsync(manager, id, "approve", "موافق");
        Assert.Equal(HttpStatusCode.OK, first.Status);
        Assert.Equal(["approved", "pending"], StepStates(first.Body));
        Assert.Equal("workflow.second_step", (await DecideAsync(manager, id, "approve")).Code);
        Assert.DoesNotContain(id, await InboxAsync(manager));
        Assert.Equal(["مستخدم الاختبار finx"], (await SendAsync(manager, HttpMethod.Get, $"v1/workflow/requests/{id}")).Body.GetProperty("canDecideNow").EnumerateArray().Select(n => n.GetString()).ToList());

        Assert.Equal("workflow.reason_required", (await DecideAsync(finance, id, "reject", " ")).Code);
        var done = await DecideAsync(finance, id, "approve");
        Assert.Equal(("approved", (string?)"approved"), (Status(done.Body), StepStates(done.Body)[1]));
        Assert.Equal("workflow.not_pending", (await DecideAsync(finance, id, "approve")).Code);

        // Below the second step's floor, one person approves and it is done.
        var small = ApprovalId(await RequestAsync(requester, w.Project, "5000"));
        var smallDone = await DecideAsync(manager, small, "approve");
        Assert.Equal("approved", Status(smallDone.Body));
        Assert.Equal(["approved", "skipped"], StepStates(smallDone.Body));

        // The owning module hears the outcome through the outbox, and the database agrees with every rule.
        await using (var events = fx.Pg.Admin.CreateCommand($"SELECT count(*) FROM {w.Tenant.Schema}.outbox WHERE event_type = 'workflow.request.decided'"))
        {
            Assert.Equal(2L, await events.ExecuteScalarAsync(Ct));
        }

        Assert.Empty(await fx.Pg.Migrator.VerifyInvariantsAsync(w.Tenant.Schema, Ct));
    }

    [Fact]
    public async Task Only_a_holder_of_the_steps_role_over_the_requests_unit_decides_or_sees_it()
    {
        var w = await WorldAsync();
        await DefineAsync(w, w.Root, Step("مدير المشروع", "0"));
        using var requester = await UserAsync(w, "reqx", ("requester", w.Project));
        using var beside = await UserAsync(w, "eastx", ("approver", w.Directorate));
        Assert.Equal(HttpStatusCode.Created, (await SendAsync(w.Admin, HttpMethod.Post, "v1/access/roles",
            new { code = "site_reviewer", name = "مراجع موقع", permissions = ReviewerPermissions })).Status);
        using var reviewer = await UserAsync(w, "revx", ("site_reviewer", w.Project));
        var id = ApprovalId(await RequestAsync(requester, w.Project, "100"));

        Assert.Equal(HttpStatusCode.NotFound, (await DecideAsync(beside, id, "approve")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(beside, HttpMethod.Get, $"v1/workflow/requests/{id}")).Status);
        Assert.Empty(await InboxAsync(beside));

        var notMine = await DecideAsync(reviewer, id, "approve");
        Assert.Equal(("workflow.not_your_step", HttpStatusCode.Forbidden), (notMine.Code, notMine.Status));
        Assert.Contains("معتمِد", notMine.Body.GetProperty("detail").GetString(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(reviewer, HttpMethod.Get, $"v1/workflow/requests/{id}")).Status);

        // Not even the system administrator approves without the step's role (constitution 6: no bypass).
        Assert.Equal("workflow.not_your_step", (await DecideAsync(w.Admin, id, "approve")).Code);
    }

    [Fact]
    public async Task A_request_with_no_route_or_no_step_for_its_amount_is_refused_not_approved()
    {
        var w = await WorldAsync();
        using var requester = await UserAsync(w, "reqx", ("requester", w.Project));
        var none = await RequestAsync(requester, w.Project, "100");
        Assert.Equal("workflow.no_route", none.Code);
        Assert.Contains("طلب اعتماد عام", none.Body.GetProperty("detail").GetString(), StringComparison.Ordinal);
        await using (var written = fx.Pg.Admin.CreateCommand($"SELECT count(*) FROM {w.Tenant.Schema}.general_requests"))
        {
            Assert.Equal(0L, await written.ExecuteScalarAsync(Ct));
        }

        await DefineAsync(w, w.Root, Step("كبير", "1000"));
        Assert.Equal("workflow.no_applicable_step", (await RequestAsync(requester, w.Project, "999.99")).Code);
        Assert.Equal("workflow.amount_invalid", (await RequestAsync(requester, w.Project, "١٠٠")).Code);
        Assert.Equal(HttpStatusCode.Created, (await RequestAsync(requester, w.Project, "1000")).Status);
    }

    [Fact]
    public async Task A_new_version_applies_to_new_requests_while_waiting_ones_keep_theirs_and_the_nearest_route_wins()
    {
        var w = await WorldAsync();
        var route = (await DefineAsync(w, w.Root, Step("مدير", "0"))).Body.GetProperty("route").GetProperty("id").GetGuid();
        using var requester = await UserAsync(w, "reqx", ("requester", w.Root));
        var before = ApprovalId(await RequestAsync(requester, w.Project, "50000"));

        var revised = await SendAsync(w.Admin, HttpMethod.Post, $"v1/workflow/routes/{route}/versions",
            new { steps = new[] { Step("مدير", "0"), Step("مالي", "10000") }, note = "طلب المالية" });
        Assert.Equal(HttpStatusCode.Created, revised.Status);
        var versions = revised.Body.GetProperty("versions").EnumerateArray().ToList();
        Assert.Equal(2, versions.Count);
        Assert.True(versions[1].GetProperty("inForce").GetBoolean());
        Assert.Equal("أضيفت الخطوة 2 «مالي» للدور approver (من 10000.00 ريال فأكثر).", Assert.Single(versions[1].GetProperty("changes").EnumerateArray()).GetString());

        var after = ApprovalId(await RequestAsync(requester, w.Project, "50000", "طلب ثان"));
        Assert.Single((await SendAsync(requester, HttpMethod.Get, $"v1/workflow/requests/{before}")).Body.GetProperty("steps").EnumerateArray());
        Assert.Equal(2, (await SendAsync(requester, HttpMethod.Get, $"v1/workflow/requests/{after}")).Body.GetProperty("steps").GetArrayLength());

        Assert.Equal("workflow.no_change", (await SendAsync(w.Admin, HttpMethod.Post, $"v1/workflow/routes/{route}/versions",
            new { steps = new[] { Step("مدير", "0"), Step("مالي", "10000") }, note = "بلا تغيير" })).Code);
        Assert.Equal("workflow.role_cannot_decide", (await SendAsync(w.Admin, HttpMethod.Post, $"v1/workflow/routes/{route}/versions",
            new { steps = new[] { Step("هيكل", "0", role: "structure_manager") } })).Code);
        Assert.Equal("workflow.route_exists", (await DefineAsync(w, w.Root, Step("مكرر", "0"))).Code);

        // A project with a ladder of its own: the nearest route up the tree applies.
        Assert.Equal(HttpStatusCode.Created, (await DefineAsync(w, w.Project, Step("مدير المشروع وحده", "0"))).Status);
        var local = await RequestAsync(requester, w.Project, "50000", "طلب ثالث");
        Assert.Equal("مدير المشروع وحده", Assert.Single(local.Body.GetProperty("approval").GetProperty("steps").EnumerateArray()).GetProperty("name").GetString());
        var elsewhere = await RequestAsync(requester, w.Directorate, "50000", "طلب رابع");
        Assert.Equal(2, elsewhere.Body.GetProperty("approval").GetProperty("steps").GetArrayLength());
    }

    [Fact]
    public async Task The_author_withdraws_a_waiting_request_and_decided_steps_cannot_be_rewritten()
    {
        var w = await WorldAsync();
        await DefineAsync(w, w.Root, Step("مدير", "0"), Step("مالي", "0"));
        using var requester = await UserAsync(w, "reqx", ("requester", w.Project));
        using var other = await UserAsync(w, "othx", ("requester", w.Project));
        using var manager = await UserAsync(w, "mgrx", ("approver", w.Project));
        var sent = await RequestAsync(requester, w.Project, "300");
        var generalId = sent.Id;
        var id = ApprovalId(sent);

        var key = Guid.NewGuid().ToString();
        var once = await DecideAsync(manager, id, "approve", key: key);
        var replay = await DecideAsync(manager, id, "approve", key: key);
        Assert.Equal(HttpStatusCode.OK, once.Status);
        Assert.True(replay.Replayed);

        // Another requester cannot even see it (404); one who sees it as an approver still cannot withdraw it.
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(other, HttpMethod.Post, $"v1/workflow/general-requests/{generalId}/withdraw", new { reason = "خطأ" })).Status);
        using var seer = await UserAsync(w, "seex", ("requester", w.Project), ("approver", w.Project));
        Assert.Equal("workflow.not_your_request", (await SendAsync(seer, HttpMethod.Post, $"v1/workflow/general-requests/{generalId}/withdraw", new { reason = "خطأ" })).Code);
        var withdrawn = await SendAsync(requester, HttpMethod.Post, $"v1/workflow/general-requests/{generalId}/withdraw", new { reason = "لم يعد لازمًا" });
        Assert.Equal("cancelled", Status(withdrawn.Body.GetProperty("approval")));
        Assert.Equal(["approved", "not_reached"], StepStates(withdrawn.Body.GetProperty("approval")));
        Assert.Equal("workflow.not_pending", (await SendAsync(requester, HttpMethod.Post, $"v1/workflow/general-requests/{generalId}/withdraw", new { })).Code);

        // Behind the API: the application role cannot rewrite a decision or erase a request.
        Assert.Equal(PostgresErrorCodes.CheckViolation, await AppSqlStateAsync(w.Tenant, $"UPDATE approval_request_steps SET comment = 'غُيّر' WHERE request_id = '{id}' AND step_no = 1"));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await AppSqlStateAsync(w.Tenant, $"DELETE FROM approval_requests WHERE id = '{id}'"));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await AppSqlStateAsync(w.Tenant, $"UPDATE approval_requests SET amount = 1 WHERE id = '{id}'"));
        Assert.Empty(await fx.Pg.Migrator.VerifyInvariantsAsync(w.Tenant.Schema, Ct));
    }

    [Fact]
    public async Task An_empty_revision_reason_is_refused_first_and_writes_no_version()
    {
        var w = await WorldAsync();
        var route = (await DefineAsync(w, w.Root, Step("مدير", "0"))).Body.GetProperty("route").GetProperty("id").GetGuid();
        var changed = new { steps = new[] { Step("مدير", "0"), Step("مالي", "10000") } };
        Assert.Equal("workflow.revision_reason_required", (await SendAsync(w.Admin, HttpMethod.Post, $"v1/workflow/routes/{route}/versions", changed)).Code);
        Assert.Equal("workflow.revision_reason_required", (await SendAsync(w.Admin, HttpMethod.Post, $"v1/workflow/routes/{route}/versions", new { changed.steps, note = "   " })).Code);
        // Refused before any comparison: the same steps with no reason ask for the reason, not for a change.
        Assert.Equal("workflow.revision_reason_required", (await SendAsync(w.Admin, HttpMethod.Post, $"v1/workflow/routes/{route}/versions", new { steps = new[] { Step("مدير", "0") } })).Code);
        Assert.Single((await SendAsync(w.Admin, HttpMethod.Get, $"v1/workflow/routes/{route}")).Body.GetProperty("versions").EnumerateArray());
        Assert.Equal(HttpStatusCode.Created, (await SendAsync(w.Admin, HttpMethod.Post, $"v1/workflow/routes/{route}/versions", new { changed.steps, note = "طلب المالية" })).Status);
    }

    private static JsonElement Approval(ApiAnswer sent)
    {
        Assert.Equal(HttpStatusCode.Created, sent.Status);
        return sent.Body.GetProperty("approval");
    }

    [Fact]
    public async Task A_request_with_no_amount_passes_every_step_while_one_with_an_amount_follows_the_ranges()
    {
        var w = await WorldAsync();
        Assert.Equal(HttpStatusCode.Created, (await DefineAsync(w, w.Root, Step("الأول", "0", "5000"), Step("الثاني", "5000"))).Status);
        using var requester = await UserAsync(w, "reqx", ("requester", w.Project));
        Assert.Equal(["pending", "waiting"], StepStates(Approval(await SendAsync(requester, HttpMethod.Post, "v1/workflow/general-requests", new { unitId = w.Project, subject = "مذكرة", details = "بلا مبلغ" }))));
        Assert.Equal(["pending", "waiting"], StepStates(Approval(await RequestAsync(requester, w.Project, "0"))));
        Assert.Equal(["pending", "skipped"], StepStates(Approval(await RequestAsync(requester, w.Project, "3000"))));
        Assert.Equal(["pending", "waiting"], StepStates(Approval(await RequestAsync(requester, w.Project, "5000"))));
        Assert.Equal(["skipped", "pending"], StepStates(Approval(await RequestAsync(requester, w.Project, "5000.01"))));

        var preview = (await SendAsync(requester, HttpMethod.Get, $"v1/workflow/preview?documentType={General}&unitId={w.Project}")).Body;
        Assert.True(preview.GetProperty("canSend").GetBoolean());
        Assert.Equal([true, true], preview.GetProperty("steps").EnumerateArray().Select(s => s.GetProperty("applies").GetBoolean()).ToList());
    }

    [Fact]
    public async Task A_zero_amount_request_is_approved_in_full_at_zero_by_every_step_and_the_database_agrees()
    {
        var w = await WorldAsync();
        await DefineAsync(w, w.Root, Step("مدير", "0", "5000"), Step("مالي", "5000"));
        using var requester = await UserAsync(w, "reqx", ("requester", w.Project));
        using var manager = await UserAsync(w, "mgrx", ("approver", w.Project));
        using var finance = await UserAsync(w, "finx", ("approver", w.Root));
        var sent = await SendAsync(requester, HttpMethod.Post, "v1/workflow/general-requests", new { unitId = w.Project, subject = "مذكرة داخلية", details = "بلا مبلغ" });
        var id = ApprovalId(sent);

        Assert.Equal("workflow.partial_amount", (await SendAsync(manager, HttpMethod.Post, $"v1/workflow/requests/{id}/decisions", new { decision = "approve_partial", comment = "جزء", approvedAmount = "0.50" })).Code);
        var first = await DecideAsync(manager, id, "approve", "موافق");
        Assert.Equal(["approved", "pending"], StepStates(first.Body));
        Assert.Equal("0.00", first.Body.GetProperty("steps")[0].GetProperty("approvedAmount").GetString());
        var done = await DecideAsync(finance, id, "approve");
        Assert.Equal(("approved", "0.00"), (Status(done.Body), done.Body.GetProperty("approvedAmount").GetString()));
        Assert.Equal(["approved", "approved"], StepStates(done.Body));

        await using (var rows = fx.Pg.Admin.CreateCommand($"SELECT count(*) FROM {w.Tenant.Schema}.approval_request_steps WHERE request_id = '{id}' AND status = 'approved' AND approved_amount = 0"))
        {
            Assert.Equal(2L, await rows.ExecuteScalarAsync(Ct));
        }

        Assert.Empty(await fx.Pg.Migrator.VerifyInvariantsAsync(w.Tenant.Schema, Ct));
        // The 0011 trigger still holds: a zero approved amount on a request that has an amount is refused by the database.
        var priced = ApprovalId(await RequestAsync(requester, w.Project, "300"));
        Assert.Equal(PostgresErrorCodes.CheckViolation, await AppSqlStateAsync(w.Tenant, $"UPDATE approval_request_steps SET approved_amount = 0 WHERE request_id = '{priced}' AND step_no = 1"));
    }

    [Fact]
    public async Task The_inbox_filters_by_role_and_place_in_the_query_and_pages_correctly_among_many_requests_elsewhere()
    {
        var w = await WorldAsync();
        await DefineAsync(w, w.Root, Step("مدير", "0"));
        using var requester = await UserAsync(w, "reqx", ("requester", w.Root));
        var mine = new List<Guid>();
        var elsewhere = new List<Guid>();
        for (var i = 0; i < 18; i++)
        {
            var inProject = i % 4 == 0;
            var id = ApprovalId(await RequestAsync(requester, inProject ? w.Project : w.Directorate, "10", $"طلب {i}"));
            (inProject ? mine : elsewhere).Add(id);
        }

        using var manager = await UserAsync(w, "mgrx", ("approver", w.Project));
        using var finance = await UserAsync(w, "finx", ("approver", w.Root));
        using var beside = await UserAsync(w, "eastx", ("approver", w.Directorate));
        using var outsider = await UserAsync(w, "outx", ("requester", w.Project));
        Assert.Equal(mine, await InboxAsync(manager));
        Assert.Equal(elsewhere, await InboxAsync(beside));
        Assert.Equal(mine.Concat(elsewhere).Order().ToList(), (await InboxAsync(finance)).Order().ToList());
        Assert.Empty(await InboxAsync(outsider));

        var store = fx.Api.Services.GetRequiredService<IWorkflowStore>();
        var units = fx.Api.Services.GetRequiredService<IUnitOfWorkFactory>();
        await using var unit = await units.BeginAsync(new HttpCommandContext(w.Tenant.Id, "system:test", null, "corr-inbox"), Ct);
        var seen = new List<Guid>();
        InboxCursor? after = null;
        var pages = 0;
        while (true)
        {
            var page = await store.OpenRequestsAsync(unit, Guid.NewGuid(), [new RoleGrant("approver", w.Project)], after, 2, Ct);
            pages++;
            seen.AddRange(page.Select(r => r.Request.Id));
            if (page.Count < 2)
            {
                break;
            }

            after = InboxCursor.After(page[^1].Request);
        }

        Assert.Equal(mine, seen);
        Assert.Equal(3, pages);
        var wrongRole = await store.OpenRequestsAsync(unit, Guid.NewGuid(), [new RoleGrant("requester", w.Project), new RoleGrant("approver", w.Directorate)], null, 50, Ct);
        Assert.Equal(elsewhere, wrongRole.Select(r => r.Request.Id).ToList());
        Assert.Empty(await store.OpenRequestsAsync(unit, Guid.NewGuid(), [], null, 50, Ct));
    }

    [Fact]
    public async Task Amount_views_carry_the_currency_code_and_its_arabic_name_for_the_clients()
    {
        var w = await WorldAsync();
        var defined = await DefineAsync(w, w.Root, Step("مدير", "0", "5000"));
        var step = defined.Body.GetProperty("versions")[0].GetProperty("steps")[0];
        Assert.Equal(("SAR", "ريال", "من 0.00 إلى 5000.00 ريال"), (step.GetProperty("currency").GetString(), step.GetProperty("currencyName").GetString(), step.GetProperty("range").GetString()));
        using var requester = await UserAsync(w, "reqx", ("requester", w.Project));
        using var manager = await UserAsync(w, "mgrx", ("approver", w.Project));
        var sent = await RequestAsync(requester, w.Project, "300");
        Assert.Equal(("SAR", "ريال"), (sent.Body.GetProperty("currency").GetString(), sent.Body.GetProperty("currencyName").GetString()));
        var summary = sent.Body.GetProperty("approval").GetProperty("request");
        Assert.Equal(("SAR", "ريال"), (summary.GetProperty("currency").GetString(), summary.GetProperty("currencyName").GetString()));
        var inbox = (await SendAsync(manager, HttpMethod.Get, "v1/workflow/inbox")).Body.GetProperty("requests")[0];
        Assert.Equal(("SAR", "ريال"), (inbox.GetProperty("currency").GetString(), inbox.GetProperty("currencyName").GetString()));
    }

    /// <summary>The SQLSTATE the application role gets for the statement, acting as 'system' so RLS shows every row; null if it ran.</summary>
    private async Task<string?> AppSqlStateAsync(TenantInfo t, string sql)
    {
        await using var conn = await fx.Pg.App.OpenConnectionAsync(Ct);
        await using var tx = await conn.BeginTransactionAsync(Ct);
        await using (var set = new NpgsqlCommand("SELECT set_config('search_path', @s, true), set_config('app.tenant_id', @t, true), set_config('app.user_id', 'system', true)", conn, tx))
        {
            set.Parameters.AddWithValue("s", Identifiers.Quote(t.Schema));
            set.Parameters.AddWithValue("t", t.Id.ToString());
            await set.ExecuteNonQueryAsync(Ct);
        }

        try
        {
            await using var cmd = new NpgsqlCommand(sql, conn, tx);
            await cmd.ExecuteNonQueryAsync(Ct);
            return null;
        }
        catch (PostgresException e)
        {
            return e.SqlState;
        }
    }
}
