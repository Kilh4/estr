using System.Net;
using System.Text.Json;
using Estr.Persistence;
using Npgsql;
using static Estr.IntegrationTests.ApiCalls;

namespace Estr.IntegrationTests;

/// <summary>Slice 15: returning a request for an answer, the answer, and partial approval (docs/business-rules/workflow.md).</summary>
public sealed class WorkflowReturnTests(DatabaseFixture fx)
{
    private const string General = "workflow.general_request";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed record World(TenantInfo Tenant, HttpClient Admin, Guid Root, Guid Project);

    private async Task<World> WorldAsync()
    {
        var t = await NewTenantAsync(fx, "wfr");
        var admin = await fx.AdminHttpAsync(Host(t));
        var root = (await SendAsync(admin, HttpMethod.Get, "v1/organization/tree")).Body.GetProperty("root").GetProperty("id").GetGuid();
        var project = (await SendAsync(admin, HttpMethod.Post, "v1/organization/units", new { code = "P-1", name = "مشروع 1", kind = "project", parentId = root })).Id;
        await SendAsync(admin, HttpMethod.Post, "v1/workflow/routes", new
        {
            documentType = General, scopeUnitId = root, name = "مسار الطلبات العامة",
            steps = new object[] { new { name = "مدير المشروع", roleCode = "approver", minAmount = "0" }, new { name = "المالية", roleCode = "approver", minAmount = "0" } },
        });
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

    private static Task<ApiAnswer> DecideAsync(HttpClient by, Guid request, string decision, string? comment = null, string? amount = null) =>
        SendAsync(by, HttpMethod.Post, $"v1/workflow/requests/{request}/decisions", new { decision, comment, approvedAmount = amount });

    private static string Status(JsonElement detail) => detail.GetProperty("request").GetProperty("status").GetString()!;

    [Fact]
    public async Task A_returned_request_comes_back_to_the_same_step_after_its_requesters_answer()
    {
        var w = await WorldAsync();
        using var requester = await UserAsync(w, "reqx", ("requester", w.Project));
        using var manager = await UserAsync(w, "mgrx", ("approver", w.Project));
        using var finance = await UserAsync(w, "finx", ("approver", w.Root));
        var sent = await SendAsync(requester, HttpMethod.Post, "v1/workflow/general-requests", new { unitId = w.Project, subject = "شراء مولد", amount = "20000" });
        var generalId = sent.Id;
        var id = sent.Body.GetProperty("approval").GetProperty("request").GetProperty("id").GetGuid();

        Assert.Equal("workflow.reason_required", (await DecideAsync(manager, id, "return")).Code);
        var returned = await DecideAsync(manager, id, "return", "أرفق عرضي سعر");
        Assert.Equal("returned", Status(returned.Body));
        Assert.Equal(["pending", "waiting"], returned.Body.GetProperty("steps").EnumerateArray().Select(s => s.GetProperty("status").GetString()).ToList());
        Assert.Empty((await SendAsync(manager, HttpMethod.Get, "v1/workflow/inbox")).Body.GetProperty("requests").EnumerateArray());
        Assert.Equal("workflow.awaiting_response", (await DecideAsync(finance, id, "approve")).Code);

        var mine = (await SendAsync(requester, HttpMethod.Get, $"v1/workflow/requests/{id}")).Body;
        Assert.True(mine.GetProperty("youMustRespond").GetBoolean());
        Assert.Equal("مُرجَع لصاحبه للرد", mine.GetProperty("request").GetProperty("statusName").GetString());

        Assert.Equal("access.denied", (await SendAsync(manager, HttpMethod.Post, $"v1/workflow/general-requests/{generalId}/responses", new { text = "نيابة" })).Code);
        Assert.Equal("workflow.response_required", (await SendAsync(requester, HttpMethod.Post, $"v1/workflow/general-requests/{generalId}/responses", new { text = " " })).Code);
        var answered = await SendAsync(requester, HttpMethod.Post, $"v1/workflow/general-requests/{generalId}/responses", new { text = "أرفقت العرضين" });
        Assert.Equal(HttpStatusCode.OK, answered.Status);
        var detail = answered.Body.GetProperty("approval");
        Assert.Equal("pending", Status(detail));
        Assert.Equal(["return", "response"], detail.GetProperty("notes").EnumerateArray().Select(n => n.GetProperty("kind").GetString()).ToList());
        Assert.Equal("workflow.not_returned", (await SendAsync(requester, HttpMethod.Post, $"v1/workflow/general-requests/{generalId}/responses", new { text = "مرة ثانية" })).Code);

        var second = await DecideAsync(manager, id, "approve");
        Assert.Equal(["approved", "pending"], second.Body.GetProperty("steps").EnumerateArray().Select(s => s.GetProperty("status").GetString()).ToList());
        var done = await DecideAsync(finance, id, "approve_partial", "يكفي مولد أصغر", "15000");
        Assert.Equal(("partially_approved", "15000.00"), (Status(done.Body), done.Body.GetProperty("approvedAmount").GetString()));

        await using (var evt = fx.Pg.Admin.CreateCommand($"SELECT payload->>'approvedAmount', payload->>'outcome' FROM {w.Tenant.Schema}.outbox WHERE event_type = 'workflow.request.decided'"))
        {
            await using var r = await evt.ExecuteReaderAsync(Ct);
            Assert.True(await r.ReadAsync(Ct));
            Assert.Equal(("15000.00", "partially_approved"), (r.GetString(0), r.GetString(1)));
        }

        Assert.Empty(await fx.Pg.Migrator.VerifyInvariantsAsync(w.Tenant.Schema, Ct));
    }

    [Fact]
    public async Task A_partial_approval_only_lowers_the_amount_and_a_later_step_cannot_raise_it()
    {
        var w = await WorldAsync();
        using var requester = await UserAsync(w, "reqx", ("requester", w.Project));
        using var manager = await UserAsync(w, "mgrx", ("approver", w.Project));
        using var finance = await UserAsync(w, "finx", ("approver", w.Root));
        var id = (await SendAsync(requester, HttpMethod.Post, "v1/workflow/general-requests", new { unitId = w.Project, subject = "مواد", amount = "10000" }))
            .Body.GetProperty("approval").GetProperty("request").GetProperty("id").GetGuid();

        Assert.Equal("workflow.partial_amount", (await DecideAsync(manager, id, "approve_partial", "كامل", "10000")).Code);
        Assert.Equal("workflow.reason_required", (await DecideAsync(manager, id, "approve_partial", null, "8000")).Code);
        var first = await DecideAsync(manager, id, "approve_partial", "الكمية أقل", "8000");
        Assert.Equal("8000.00", first.Body.GetProperty("steps")[0].GetProperty("approvedAmount").GetString());

        Assert.Equal("workflow.partial_amount", (await DecideAsync(finance, id, "approve_partial", "أكثر", "9000")).Code);
        var done = await DecideAsync(finance, id, "approve");
        Assert.Equal(("partially_approved", "8000.00"), (Status(done.Body), done.Body.GetProperty("approvedAmount").GetString()));
        Assert.Empty(await fx.Pg.Migrator.VerifyInvariantsAsync(w.Tenant.Schema, Ct));
    }

    [Fact]
    public async Task A_returned_request_can_be_withdrawn_and_the_database_refuses_skipping_the_answer()
    {
        var w = await WorldAsync();
        using var requester = await UserAsync(w, "reqx", ("requester", w.Project));
        using var manager = await UserAsync(w, "mgrx", ("approver", w.Project));
        var sent = await SendAsync(requester, HttpMethod.Post, "v1/workflow/general-requests", new { unitId = w.Project, subject = "سفر", amount = "900" });
        var id = sent.Body.GetProperty("approval").GetProperty("request").GetProperty("id").GetGuid();
        await DecideAsync(manager, id, "return", "ما الغرض؟");

        // Behind the API, a returned request cannot jump to approved without its answer.
        await using (var conn = await fx.Pg.App.OpenConnectionAsync(Ct))
        await using (var tx = await conn.BeginTransactionAsync(Ct))
        {
            await using (var set = new NpgsqlCommand("SELECT set_config('search_path', @s, true), set_config('app.tenant_id', @t, true), set_config('app.user_id', 'system', true)", conn, tx))
            {
                set.Parameters.AddWithValue("s", Identifiers.Quote(w.Tenant.Schema));
                set.Parameters.AddWithValue("t", w.Tenant.Id.ToString());
                await set.ExecuteNonQueryAsync(Ct);
            }

            await using var jump = new NpgsqlCommand($"UPDATE approval_requests SET status = 'approved', decided_at = now(), approved_amount = amount WHERE id = '{id}'", conn, tx);
            Assert.Equal(PostgresErrorCodes.CheckViolation, (await Assert.ThrowsAsync<PostgresException>(() => jump.ExecuteNonQueryAsync(Ct))).SqlState);
        }

        var withdrawn = await SendAsync(requester, HttpMethod.Post, $"v1/workflow/general-requests/{sent.Id}/withdraw", new { reason = "أُلغي السفر" });
        Assert.Equal("cancelled", Status(withdrawn.Body.GetProperty("approval")));
        Assert.Empty(await fx.Pg.Migrator.VerifyInvariantsAsync(w.Tenant.Schema, Ct));
    }
}
