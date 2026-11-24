using System.Net;
using System.Text.Json;
using static Estr.IntegrationTests.ApiCalls;

namespace Estr.IntegrationTests;

/// <summary>Slice 14: the check before sending, and "no approver" as an exception item with an owner (constitution 17).</summary>
public sealed class WorkflowExceptionsTests(DatabaseFixture fx)
{
    private const string General = "workflow.general_request";

    private static readonly string[] FinancePermissions = ["workflow.tasks.decide", "workflow.requests.view"];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed record World(Estr.Persistence.TenantInfo Tenant, HttpClient Admin, Guid Root, Guid Project);

    private async Task<World> WorldAsync()
    {
        var t = await NewTenantAsync(fx, "wfx");
        var admin = await fx.AdminHttpAsync(Host(t));
        var root = (await SendAsync(admin, HttpMethod.Get, "v1/organization/tree")).Body.GetProperty("root").GetProperty("id").GetGuid();
        var project = (await SendAsync(admin, HttpMethod.Post, "v1/organization/units", new { code = "P-1", name = "مشروع 1", kind = "project", parentId = root })).Id;
        return new World(t, admin, root, project);
    }

    private async Task<HttpClient> UserAsync(World w, string username, params (string Role, Guid Unit)[] roles)
    {
        await fx.EnsureUserAsync(Host(w.Tenant), username, DatabaseFixture.TestPassword);
        foreach (var (role, unit) in roles)
        {
            Assert.Equal(HttpStatusCode.Created, (await SendAsync(w.Admin, HttpMethod.Post, "v1/access/assignments", new { username, roleCode = role, unitId = unit })).Status);
        }

        return await fx.UserHttpAsync(Host(w.Tenant), username);
    }

    private static object Step(string name, string min, string role = "approver") => new { name, roleCode = role, minAmount = min };

    private static Task<ApiAnswer> DefineAsync(World w, object[] steps, string? owner = null) =>
        SendAsync(w.Admin, HttpMethod.Post, "v1/workflow/routes", new { documentType = General, scopeUnitId = w.Root, name = "مسار الطلبات العامة", steps, ownerUsername = owner });

    private static Task<ApiAnswer> RequestAsync(HttpClient by, Guid unit, string amount) =>
        SendAsync(by, HttpMethod.Post, "v1/workflow/general-requests", new { unitId = unit, subject = "عهدة موقع", amount });

    private static async Task<List<JsonElement>> ExceptionsAsync(HttpClient by, bool all = false) =>
        (await SendAsync(by, HttpMethod.Get, "v1/workflow/exceptions" + (all ? "?all=true" : string.Empty))).Body.GetProperty("exceptions").EnumerateArray().ToList();

    private static Task<ApiAnswer> ResolveAsync(HttpClient by, Guid id, string action, string note) =>
        SendAsync(by, HttpMethod.Post, $"v1/workflow/exceptions/{id}/resolve", new { action, note });

    private static Guid ApprovalId(ApiAnswer a) => a.Body.GetProperty("approval").GetProperty("request").GetProperty("id").GetGuid();

    [Fact]
    public async Task A_returned_request_with_a_revoked_approver_reopens_with_an_owned_exception()
    {
        var w = await WorldAsync();
        var stepName = new string('م', 80);
        var subject = new string('ع', 120);
        await DefineAsync(w, [Step(stepName, "0")]);
        using var requester = await UserAsync(w, "sender", ("requester", w.Project));
        using var manager = await UserAsync(w, "manager");
        var grant = await SendAsync(w.Admin, HttpMethod.Post, "v1/access/assignments", new { username = "manager", roleCode = "approver", unitId = w.Project });
        var sent = await SendAsync(requester, HttpMethod.Post, "v1/workflow/general-requests", new { unitId = w.Project, subject, amount = "10" });
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(manager, HttpMethod.Post, $"v1/workflow/requests/{ApprovalId(sent)}/decisions",
            new { decision = "return", comment = "أرفق أمر الشراء", step = 1 })).Status);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(w.Admin, HttpMethod.Post, $"v1/access/assignments/{grant.Id}/revoke")).Status);
        var answered = await SendAsync(requester, HttpMethod.Post, $"v1/workflow/general-requests/{sent.Id}/responses", new { text = "أرفقت أمر الشراء." });
        Assert.Equal(HttpStatusCode.OK, answered.Status);
        var item = Assert.Single(await ExceptionsAsync(w.Admin));
        Assert.Equal(ApprovalId(sent), item.GetProperty("subjectId").GetGuid());
        Assert.Contains(stepName, item.GetProperty("title").GetString(), StringComparison.Ordinal);
        Assert.Contains(subject, item.GetProperty("detail").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_preview_is_scoped_to_places_where_the_user_can_submit()
    {
        var w = await WorldAsync();
        using var requester = await UserAsync(w, "sender", ("requester", w.Project));
        var outside = await SendAsync(requester, HttpMethod.Get, $"v1/workflow/preview?documentType={General}&unitId={w.Root}&amount=1");
        Assert.Equal(HttpStatusCode.NotFound, outside.Status);
        Assert.False(outside.Body.TryGetProperty("steps", out _));
    }

    [Fact]
    public async Task A_step_nobody_else_holds_becomes_an_item_for_the_route_owner_not_a_silent_wait()
    {
        var w = await WorldAsync();
        await DefineAsync(w, [Step("مدير المشروع", "0")]);
        using var requester = await UserAsync(w, "reqx", ("requester", w.Project), ("approver", w.Project));

        // Before sending, the sender is told the request would stall and why.
        var preview = (await SendAsync(requester, HttpMethod.Get, $"v1/workflow/preview?documentType={General}&unitId={w.Project}&amount=300")).Body;
        Assert.True(preview.GetProperty("canSend").GetBoolean());
        Assert.Equal("workflow.step_without_approver", Assert.Single(preview.GetProperty("problems").EnumerateArray()).GetProperty("code").GetString());

        var id = ApprovalId(await RequestAsync(requester, w.Project, "300"));
        var item = Assert.Single(await ExceptionsAsync(w.Admin));
        var itemId = item.GetProperty("id").GetGuid();
        Assert.Equal(("workflow.no_approver", id), (item.GetProperty("kind").GetString(), item.GetProperty("subjectId").GetGuid()));
        Assert.Contains("مدير المشروع", item.GetProperty("title").GetString(), StringComparison.Ordinal);
        Assert.Contains("معتمِد", item.GetProperty("detail").GetString(), StringComparison.Ordinal);
        Assert.InRange(item.GetProperty("dueAt").GetDateTime(), TimeProvider.System.GetUtcNow().UtcDateTime.AddDays(1.9), TimeProvider.System.GetUtcNow().UtcDateTime.AddDays(2.1));
        Assert.Empty(await ExceptionsAsync(requester));

        // Closing it while nothing changed is refused: the item is not cleared by saying so.
        Assert.Equal("workflow.still_no_approver", (await ResolveAsync(w.Admin, itemId, "approver_available", "تم")).Code);
        Assert.Equal("workflow.resolution_required", (await ResolveAsync(w.Admin, itemId, "approver_available", " ")).Code);

        using var manager = await UserAsync(w, "mgrx", ("approver", w.Project));
        var resolved = await ResolveAsync(w.Admin, itemId, "approver_available", "أُسند دور معتمد لمدير المشروع");
        Assert.Equal(("resolved", "أُسند دور معتمد لمدير المشروع"), (resolved.Body.GetProperty("status").GetString(), resolved.Body.GetProperty("resolution").GetString()));
        Assert.Empty(await ExceptionsAsync(w.Admin));
        Assert.Equal("workflow.exception_closed", (await ResolveAsync(w.Admin, itemId, "approver_available", "مرة أخرى")).Code);

        Assert.Equal("approved", (await SendAsync(manager, HttpMethod.Post, $"v1/workflow/requests/{id}/decisions", new { decision = "approve" })).Body.GetProperty("request").GetProperty("status").GetString());
        Assert.Empty(await fx.Pg.Migrator.VerifyInvariantsAsync(w.Tenant.Schema, Ct));
    }

    [Fact]
    public async Task Reaching_a_step_nobody_holds_raises_an_item_and_ending_the_request_closes_it()
    {
        var w = await WorldAsync();
        Assert.Equal(HttpStatusCode.Created, (await SendAsync(w.Admin, HttpMethod.Post, "v1/access/roles", new { code = "finance_approver", name = "معتمد مالي", permissions = FinancePermissions })).Status);
        await DefineAsync(w, [Step("مدير المشروع", "0"), Step("المالية", "0", "finance_approver")]);
        using var requester = await UserAsync(w, "reqx", ("requester", w.Project));
        using var manager = await UserAsync(w, "mgrx", ("approver", w.Project));
        var sent = await RequestAsync(requester, w.Project, "5000");
        var id = ApprovalId(sent);
        Assert.Empty(await ExceptionsAsync(w.Admin));

        await SendAsync(manager, HttpMethod.Post, $"v1/workflow/requests/{id}/decisions", new { decision = "approve" });
        var item = Assert.Single(await ExceptionsAsync(w.Admin));
        Assert.Equal(2, item.GetProperty("stepNo").GetInt32());

        await SendAsync(requester, HttpMethod.Post, $"v1/workflow/general-requests/{sent.Id}/withdraw", new { reason = "تأخر" });
        Assert.Empty(await ExceptionsAsync(w.Admin));
        await using (var cmd = fx.Pg.Admin.CreateCommand($"SELECT resolution FROM {w.Tenant.Schema}.exception_items WHERE id = '{item.GetProperty("id").GetGuid()}'"))
        {
            Assert.Equal("انتهى الطلب: مسحوب.", await cmd.ExecuteScalarAsync(Ct));
        }

        Assert.Empty(await fx.Pg.Migrator.VerifyInvariantsAsync(w.Tenant.Schema, Ct));
    }

    [Fact]
    public async Task The_named_owner_receives_the_item_and_may_withdraw_the_stuck_request()
    {
        var w = await WorldAsync();
        using var owner = await UserAsync(w, "wfadminx", ("workflow_administrator", w.Root));
        Assert.Equal("workflow.owner_unknown", (await DefineAsync(w, [Step("مدير", "0")], owner: "nobodyx")).Code);
        await DefineAsync(w, [Step("مدير", "0")], owner: "wfadminx");
        using var requester = await UserAsync(w, "reqx", ("requester", w.Project));
        var id = ApprovalId(await RequestAsync(requester, w.Project, "100"));

        Assert.Empty(await ExceptionsAsync(w.Admin));
        var item = Assert.Single(await ExceptionsAsync(owner));
        Assert.Single(await ExceptionsAsync(w.Admin, all: true));
        Assert.Equal("access.denied", (await SendAsync(requester, HttpMethod.Get, "v1/workflow/exceptions?all=true")).Code);
        Assert.Equal("access.denied", (await ResolveAsync(requester, item.GetProperty("id").GetGuid(), "withdraw_request", "لا")).Code);

        var done = await ResolveAsync(owner, item.GetProperty("id").GetGuid(), "withdraw_request", "لا معتمد في المشروع هذا الشهر");
        Assert.Equal(HttpStatusCode.OK, done.Status);
        Assert.Equal("cancelled", (await SendAsync(requester, HttpMethod.Get, $"v1/workflow/requests/{id}")).Body.GetProperty("request").GetProperty("status").GetString());
        Assert.Empty(await fx.Pg.Migrator.VerifyInvariantsAsync(w.Tenant.Schema, Ct));
    }

    [Fact]
    public async Task The_preview_shows_the_path_and_the_names_and_writes_nothing()
    {
        var w = await WorldAsync();
        using var requester = await UserAsync(w, "reqx", ("requester", w.Project));
        Assert.Equal("workflow.no_route", Assert.Single((await SendAsync(requester, HttpMethod.Get, $"v1/workflow/preview?documentType={General}&unitId={w.Project}&amount=10")).Body.GetProperty("problems").EnumerateArray()).GetProperty("code").GetString());

        await DefineAsync(w, [Step("مدير", "0"), Step("مالي", "10000")]);
        using var only = await UserAsync(w, "onlyx", ("approver", w.Root));
        var both = (await SendAsync(requester, HttpMethod.Get, $"v1/workflow/preview?documentType={General}&unitId={w.Project}&amount=25000")).Body;
        Assert.Equal(["مستخدم الاختبار onlyx"], both.GetProperty("steps")[1].GetProperty("approvers").EnumerateArray().Select(a => a.GetString()).ToList());
        Assert.Equal("workflow.same_person_twice", Assert.Single(both.GetProperty("problems").EnumerateArray()).GetProperty("code").GetString());

        var small = (await SendAsync(requester, HttpMethod.Get, $"v1/workflow/preview?documentType={General}&unitId={w.Project}&amount=500")).Body;
        Assert.Equal([true, false], small.GetProperty("steps").EnumerateArray().Select(s => s.GetProperty("applies").GetBoolean()).ToList());
        Assert.Empty(small.GetProperty("problems").EnumerateArray());
        Assert.False((await SendAsync(requester, HttpMethod.Get, $"v1/workflow/preview?documentType={General}&unitId={w.Project}&amount=abc")).Body.GetProperty("canSend").GetBoolean());

        await using var written = fx.Pg.Admin.CreateCommand($"SELECT count(*) FROM {w.Tenant.Schema}.approval_requests");
        Assert.Equal(0L, await written.ExecuteScalarAsync(Ct));
    }
}
