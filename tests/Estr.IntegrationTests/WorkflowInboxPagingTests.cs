using System.Net;
using System.Reflection;
using System.Text.Json;
using Estr.Application;
using Estr.Kernel;
using Estr.Platform.Workflow.Application;
using Estr.Platform.Workflow.Domain;
using Estr.Web;
using Microsoft.Extensions.DependencyInjection;
using static Estr.IntegrationTests.ApiCalls;

namespace Estr.IntegrationTests;

/// <summary>
/// The inbox pages by keyset beyond 200 requests through the API (I6), and the store tells a missing row from a currency
/// mismatch and refuses an amount beyond its currency before the database does (I5, 0013), on a real PostgreSQL.
/// </summary>
public sealed class WorkflowInboxPagingTests(DatabaseFixture fx)
{
    private const string General = "workflow.general_request";

    private static readonly Currency Usd = (Currency)typeof(Currency)
        .GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic)[0]
        .Invoke(["USD", 2]);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<(Estr.Persistence.TenantInfo Tenant, HttpClient Admin, Guid Root)> WorldAsync(string prefix)
    {
        var tenant = await NewTenantAsync(fx, prefix);
        var admin = await fx.AdminHttpAsync(Host(tenant));
        var root = (await SendAsync(admin, HttpMethod.Get, "v1/organization/tree")).Body.GetProperty("root").GetProperty("id").GetGuid();
        var route = await SendAsync(admin, HttpMethod.Post, "v1/workflow/routes",
            new { documentType = General, scopeUnitId = root, name = "مسار الصندوق", steps = new[] { new { name = "المراجعة", roleCode = "approver", minAmount = "0" } } });
        Assert.Equal(HttpStatusCode.Created, route.Status);
        return (tenant, admin, root);
    }

    [Fact]
    public async Task The_inbox_pages_past_two_hundred_with_a_next_cursor_in_order_without_skipping_or_repeating()
    {
        var (tenant, admin, root) = await WorldAsync("inbox");
        using var approver = await fx.UserHttpAsync(Host(tenant), "pager");
        await fx.BootstrapRoleAsync(Host(tenant), "pager", "approver");
        var sent = new List<Guid>();
        for (var i = 0; i < WorkflowQueries.InboxPageSize + 5; i++)
        {
            var answer = await SendAsync(admin, HttpMethod.Post, "v1/workflow/general-requests", new { unitId = root, subject = "طلب " + i, amount = "10.00" });
            Assert.Equal(HttpStatusCode.Created, answer.Status);
            sent.Add(answer.Body.GetProperty("approval").GetProperty("request").GetProperty("id").GetGuid());
        }

        var first = await SendAsync(approver, HttpMethod.Get, "v1/workflow/inbox");
        Assert.Equal(HttpStatusCode.OK, first.Status);
        var page1 = Rows(first.Body);
        Assert.Equal(WorkflowQueries.InboxPageSize, page1.Count);
        var cursor = first.Body.GetProperty("nextCursor").GetString();
        Assert.False(string.IsNullOrEmpty(cursor));

        var second = await SendAsync(approver, HttpMethod.Get, "v1/workflow/inbox?cursor=" + Uri.EscapeDataString(cursor!));
        Assert.Equal(HttpStatusCode.OK, second.Status);
        var page2 = Rows(second.Body);
        Assert.Equal(5, page2.Count);
        Assert.Equal(JsonValueKind.Null, second.Body.GetProperty("nextCursor").ValueKind);

        var all = page1.Concat(page2).ToList();
        Assert.Equal(all.Count, all.Select(r => r.Id).Distinct().Count());
        Assert.Equal(sent.Order().ToList(), all.Select(r => r.Id).Order().ToList());
        Assert.Equal(all.OrderBy(r => r.At).ThenBy(r => r.Id).Select(r => r.Id).ToList(), all.Select(r => r.Id).ToList());
        Assert.True(page1[^1].At <= page2[0].At);

        var bad = await SendAsync(approver, HttpMethod.Get, "v1/workflow/inbox?cursor=not-a-cursor");
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "workflow.cursor_invalid"), (bad.Status, bad.Code));
    }

    [Fact]
    public async Task The_store_tells_a_missing_row_from_a_currency_mismatch_and_writes_an_update_that_approves_nothing()
    {
        var (tenant, admin, root) = await WorldAsync("ensure");
        var sent = await SendAsync(admin, HttpMethod.Post, "v1/workflow/general-requests", new { unitId = root, subject = "عملة", amount = "5.00" });
        var id = sent.Body.GetProperty("approval").GetProperty("request").GetProperty("id").GetGuid();
        var store = fx.Api.Services.GetRequiredService<IWorkflowStore>();
        var units = fx.Api.Services.GetRequiredService<IUnitOfWorkFactory>();
        var context = new HttpCommandContext(tenant.Id, "system:test", null, "corr-ensure");
        var now = ApprovalRules.Microseconds(TimeProvider.System.GetUtcNow());

        await using (var unit = await units.BeginAsync(context, Ct))
        {
            var missingStep = await Assert.ThrowsAsync<InvalidOperationException>(() => store.UpdateStepAsync(unit, Guid.NewGuid(), 1, StepStatus.Rejected, Guid.NewGuid(), now, "x", Ct));
            Assert.Contains("does not exist", missingStep.Message, StringComparison.Ordinal);
            var missingRequest = await Assert.ThrowsAsync<InvalidOperationException>(() => store.SetOpenStatusAsync(unit, Guid.NewGuid(), "returned", Ct));
            Assert.Contains("does not exist", missingRequest.Message, StringComparison.Ordinal);
            var missingApproved = await Assert.ThrowsAsync<InvalidOperationException>(() => store.CloseRequestAsync(unit, Guid.NewGuid(), "approved", now, Money.Of(5m, Currency.Sar), Ct));
            Assert.Contains("does not exist", missingApproved.Message, StringComparison.Ordinal);
        }

        await using (var unit = await units.BeginAsync(context, Ct))
        {
            var mismatch = await Assert.ThrowsAsync<DomainException>(() => store.CloseRequestAsync(unit, id, "approved", now, Money.Of(5m, Usd), Ct));
            Assert.Equal("money.currency_mismatch", mismatch.Code);
            Assert.Contains("USD", mismatch.Message, StringComparison.Ordinal);
            Assert.Contains("SAR", mismatch.Message, StringComparison.Ordinal);
            var stepMismatch = await Assert.ThrowsAsync<DomainException>(() => store.UpdateStepAsync(unit, id, 1, StepStatus.Approved, Guid.NewGuid(), now, string.Empty, Money.Of(5m, Usd), Ct));
            Assert.Equal("money.currency_mismatch", stepMismatch.Code);
        }

        await using (var unit = await units.BeginAsync(context, Ct))
        {
            // Nothing approved (no amount, no currency filter) on a row that exists: written, no complaint.
            await store.UpdateStepAsync(unit, id, 1, StepStatus.Pending, null, null, "ملاحظة", Ct);
            Assert.Equal("ملاحظة", Assert.Single(await store.PlanAsync(unit, id, Ct)).Comment);
        }
    }

    [Fact]
    public async Task The_store_refuses_an_amount_beyond_its_currency_before_the_database_and_keeps_two_decimals_exactly()
    {
        var (tenant, admin, root) = await WorldAsync("scale");
        var unitId = (await SendAsync(admin, HttpMethod.Post, "v1/organization/units", new { code = "P-S", name = "مشروع الخانات", kind = "project", parentId = root })).Id;
        var store = fx.Api.Services.GetRequiredService<IWorkflowStore>();
        var units = fx.Api.Services.GetRequiredService<IUnitOfWorkFactory>();
        var context = new HttpCommandContext(tenant.Id, "user:test", null, "corr-scale");
        var now = ApprovalRules.Microseconds(TimeProvider.System.GetUtcNow());
        var route = new RouteRow(Guid.NewGuid(), General, unitId, "حدود بخانتين", now, "user:test", null);
        await using (var unit = await units.BeginAsync(context, Ct))
        {
            await store.InsertRouteAsync(unit, route, Ct);
            var fine = new RouteStep(1, "دقيق", "approver", Money.Of(0.0001m, Currency.Sar), null);
            var refused = await Assert.ThrowsAsync<DomainException>(() => store.InsertVersionAsync(unit, new RouteVersionRow(route.Id, 1, now, string.Empty, now, "user:test", [fine]), Ct));
            Assert.Equal("money.not_rounded", refused.Code);
        }

        var step = new RouteStep(1, "خانتان", "approver", Money.Of(0.01m, Currency.Sar), Money.Of(1234.56m, Currency.Sar));
        await using (var unit = await units.BeginAsync(context, Ct))
        {
            await store.InsertRouteAsync(unit, route, Ct);
            await store.InsertVersionAsync(unit, new RouteVersionRow(route.Id, 1, now, string.Empty, now, "user:test", [step]), Ct);
            await unit.CommitAsync(Ct);
        }

        await using (var unit = await units.BeginAsync(context, Ct))
        {
            Assert.Equal(step, Assert.Single(Assert.Single(await store.VersionsAsync(unit, route.Id, Ct)).Steps));
        }

        await using var raw = fx.Pg.Admin.CreateCommand($"SELECT min_amount::text || '|' || max_amount::text || '|' || currency FROM {tenant.Schema}.approval_route_steps WHERE route_id = '{route.Id}'");
        Assert.Equal("0.01|1234.56|SAR", await raw.ExecuteScalarAsync(Ct));
    }

    private static List<(Guid Id, DateTimeOffset At)> Rows(JsonElement body) =>
        body.GetProperty("requests").EnumerateArray().Select(r => (r.GetProperty("id").GetGuid(), r.GetProperty("requestedAt").GetDateTimeOffset())).ToList();
}
