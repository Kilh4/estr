using System.Globalization;
using System.Net;
using System.Text.Json;
using Estr.Application;
using Estr.Kernel;
using Estr.Platform.Access.Contracts;
using Estr.Platform.Workflow.Application;
using Estr.Platform.Workflow.Contracts;
using Estr.Platform.Workflow.Domain;
using Estr.Web;
using Microsoft.Extensions.DependencyInjection;
using static Estr.IntegrationTests.ApiCalls;

namespace Estr.IntegrationTests;

/// <summary>Workflow amounts are Money (BR-MNY01) and its times are instants: the behaviour through the API and the store, on a real PostgreSQL.</summary>
public sealed class WorkflowMoneyTimeTests(DatabaseFixture fx)
{
    private const string General = "workflow.general_request";

    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed record World(Estr.Persistence.TenantInfo Tenant, HttpClient Admin, Guid Root);

    private async Task<World> WorldAsync()
    {
        var tenant = await NewTenantAsync(fx, "wm");
        var admin = await fx.AdminHttpAsync(Host(tenant));
        var root = (await SendAsync(admin, HttpMethod.Get, "v1/organization/tree")).Body.GetProperty("root").GetProperty("id").GetGuid();
        return new World(tenant, admin, root);
    }

    private static object Step(string name, string min, string? max = null) => new { name, roleCode = "approver", minAmount = min, maxAmount = max };

    private static Task<ApiAnswer> DefineAsync(World w, params object[] steps) =>
        SendAsync(w.Admin, HttpMethod.Post, "v1/workflow/routes", new { documentType = General, scopeUnitId = w.Root, name = "مسار الحدود", steps });

    private static Task<ApiAnswer> RequestAsync(HttpClient by, Guid unit, string amount) =>
        SendAsync(by, HttpMethod.Post, "v1/workflow/general-requests", new { unitId = unit, subject = "حد", details = "للموقع", amount });

    private async Task<long> CountAsync(string schema, string table)
    {
        await using var cmd = fx.Pg.Admin.CreateCommand($"SELECT count(*) FROM {schema}.{table}");
        return Assert.IsType<long>(await cmd.ExecuteScalarAsync(Ct));
    }

    [Fact]
    public async Task A_limit_is_inclusive_on_both_sides_and_one_halala_over_goes_to_the_next_step()
    {
        var w = await WorldAsync();
        Assert.Equal(HttpStatusCode.Created, (await DefineAsync(w, Step("صغير", "0", "1500.00"), Step("كبير", "1500.01"))).Status);
        foreach (var (amount, expected) in new[] { ("0", "pending|waiting"), ("0.00", "pending|waiting"), ("1500", "pending|skipped"), ("1500.00", "pending|skipped"), ("1500.01", "skipped|pending") })
        {
            var sent = await RequestAsync(w.Admin, w.Root, amount);
            Assert.Equal(HttpStatusCode.Created, sent.Status);
            var steps = sent.Body.GetProperty("approval").GetProperty("steps").EnumerateArray().Select(s => s.GetProperty("status").GetString());
            Assert.Equal(expected, string.Join('|', steps));
        }
    }

    [Fact]
    public async Task An_amount_between_two_steps_is_refused_and_never_approved_silently()
    {
        var w = await WorldAsync();
        await DefineAsync(w, Step("صغير", "0", "1500.00"), Step("كبير", "2000"));
        var gap = await RequestAsync(w.Admin, w.Root, "1500.01");
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "workflow.no_applicable_step"), (gap.Status, gap.Code));
        Assert.Contains("1500.01", gap.Body.GetProperty("detail").GetString(), StringComparison.Ordinal);
        Assert.Equal(0L, await CountAsync(w.Tenant.Schema, "general_requests"));
        Assert.Equal(0L, await CountAsync(w.Tenant.Schema, "approval_requests"));
    }

    [Fact]
    public async Task A_third_or_fifth_decimal_is_refused_at_the_api_and_nothing_is_written()
    {
        var w = await WorldAsync();
        await DefineAsync(w, Step("الكل", "0"));
        var before = await CountAsync(w.Tenant.Schema, "approval_route_steps");
        foreach (var amount in new[] { "1.234", "1.2345", "1.23456", "10.00001" })
        {
            var refused = await RequestAsync(w.Admin, w.Root, amount);
            Assert.Equal((HttpStatusCode.UnprocessableEntity, "workflow.amount_invalid"), (refused.Status, refused.Code));
        }

        var step = await DefineAsync(w, Step("حد", "0", "10.12345"));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "workflow.amount_invalid"), (step.Status, step.Code));
        var preview = await SendAsync(w.Admin, HttpMethod.Get, $"v1/workflow/preview?documentType={General}&unitId={w.Root}&amount=1.23456");
        Assert.Equal("workflow.amount_invalid", Assert.Single(preview.Body.GetProperty("problems").EnumerateArray()).GetProperty("code").GetString());
        Assert.Equal(0L, await CountAsync(w.Tenant.Schema, "general_requests"));
        Assert.Equal(before, await CountAsync(w.Tenant.Schema, "approval_route_steps"));
    }

    [Fact]
    public async Task The_wire_stays_two_decimals_text_for_amounts()
    {
        var w = await WorldAsync();
        var defined = await DefineAsync(w, Step("الكل", "0", "99999.5"));
        var sent = await RequestAsync(w.Admin, w.Root, "1500.5");
        var request = sent.Body.GetProperty("approval").GetProperty("request");
        Assert.Equal("1500.50", request.GetProperty("amount").GetString());
        Assert.Equal("1500.50", sent.Body.GetProperty("amount").GetString());
        var first = defined.Body.GetProperty("versions")[0].GetProperty("steps")[0];
        Assert.Equal(("0.00", "99999.50"), (first.GetProperty("minAmount").GetString(), first.GetProperty("maxAmount").GetString()));
    }

    [Fact]
    public async Task A_sar_amount_with_four_decimals_is_refused_by_the_store_and_by_the_database_and_two_decimals_read_back()
    {
        // Until 0013 the store kept four decimals of SAR. 0013 holds every workflow amount at its currency's scale (BR-MNY05):
        // the store refuses first (money.not_rounded), and the database refuses a raw write (amount_at_currency_scale).
        var w = await WorldAsync();
        var store = fx.Api.Services.GetRequiredService<IWorkflowStore>();
        var units = fx.Api.Services.GetRequiredService<IUnitOfWorkFactory>();
        var context = new HttpCommandContext(w.Tenant.Id, "user:test", null, "corr-money");
        var now = new DateTime(2026, 11, 24, 8, 0, 0, DateTimeKind.Utc);
        var route = new RouteRow(Guid.NewGuid(), General, w.Root, "حد بخانتين", now, "user:test", null);
        var four = new RouteStep(1, "دقيق", "approver", Money.Of(0.0001m, Currency.Sar), Money.Of(1234.5678m, Currency.Sar));
        await using (var unit = await units.BeginAsync(context, Ct))
        {
            await store.InsertRouteAsync(unit, route, Ct);
            Assert.Equal("money.not_rounded", (await Assert.ThrowsAsync<DomainException>(() => store.InsertVersionAsync(unit, new RouteVersionRow(route.Id, 1, now, string.Empty, now, "user:test", [four]), Ct))).Code);
        }

        var step = new RouteStep(1, "دقيق", "approver", Money.Of(0.01m, Currency.Sar), Money.Of(1234.56m, Currency.Sar));
        await using (var unit = await units.BeginAsync(context, Ct))
        {
            await store.InsertRouteAsync(unit, route, Ct);
            await store.InsertVersionAsync(unit, new RouteVersionRow(route.Id, 1, now, string.Empty, now, "user:test", [step]), Ct);
            await unit.CommitAsync(Ct);
        }

        await using (var unit = await units.BeginAsync(context, Ct))
        {
            var read = Assert.Single(Assert.Single(await store.VersionsAsync(unit, route.Id, Ct)).Steps);
            Assert.Equal(step, read);
            Assert.Equal("1234.56 SAR", read.MaxAmount!.ToString());
            Assert.True(read.AppliesTo(Money.Of(1234.56m, Currency.Sar)));
            Assert.False(read.AppliesTo(Money.Of(1234.57m, Currency.Sar)));
            Assert.False(read.AppliesTo(Money.Zero(Currency.Sar)));
        }

        await using (var raw = fx.Pg.Admin.CreateCommand($"SELECT min_amount::text || '|' || max_amount::text || '|' || currency FROM {w.Tenant.Schema}.approval_route_steps"))
        {
            Assert.Equal("0.01|1234.56|SAR", await raw.ExecuteScalarAsync(Ct));
        }

        await using var direct = fx.Pg.Admin.CreateCommand(
            $"INSERT INTO {w.Tenant.Schema}.general_requests (tenant_id, id, unit_id, subject, amount, currency, created_by, created_at) SELECT tenant_id, gen_random_uuid(), id, 'four', 1234.5678, 'SAR', gen_random_uuid(), now() FROM {w.Tenant.Schema}.org_units WHERE id = '{w.Root}'");
        var refused = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => direct.ExecuteNonQueryAsync(Ct));
        Assert.Equal(("23514", "general_requests_amount_scale"), (refused.SqlState, refused.ConstraintName));
    }

    private static DateTimeOffset Microseconds(DateTimeOffset value) => new(value.UtcTicks - (value.UtcTicks % 10), TimeSpan.Zero);

    [Fact]
    public async Task An_effective_from_sent_as_plus_three_is_read_back_as_the_same_instant_at_offset_zero_to_the_microsecond()
    {
        var w = await WorldAsync();
        var instant = Microseconds(TimeProvider.System.GetUtcNow().AddDays(3)).AddTicks(1230);
        var sent = instant.ToOffset(TimeSpan.FromHours(3)).ToString("O", CultureInfo.InvariantCulture);
        Assert.EndsWith("+03:00", sent, StringComparison.Ordinal);
        var defined = await SendAsync(w.Admin, HttpMethod.Post, "v1/workflow/routes",
            new { documentType = General, scopeUnitId = w.Root, name = "مسار مؤرخ", steps = new[] { Step("الكل", "0") }, effectiveFrom = sent });
        Assert.Equal(HttpStatusCode.Created, defined.Status);
        var wire = defined.Body.GetProperty("versions")[0].GetProperty("effectiveFrom");
        Assert.Equal(instant, wire.GetDateTimeOffset());
        Assert.Equal(TimeSpan.Zero, wire.GetDateTimeOffset().Offset);
        Assert.EndsWith("+00:00", wire.GetString(), StringComparison.Ordinal);

        await using var raw = fx.Pg.Admin.CreateCommand($"SELECT effective_from FROM {w.Tenant.Schema}.approval_route_versions");
        await using var reader = await raw.ExecuteReaderAsync(Ct);
        Assert.True(await reader.ReadAsync(Ct));
        Assert.Equal(instant, reader.GetFieldValue<DateTimeOffset>(0));
    }

    [Fact]
    public async Task A_time_in_the_past_is_judged_on_the_instant_whatever_offset_the_client_used()
    {
        var w = await WorldAsync();
        var past = TimeProvider.System.GetUtcNow().AddHours(-1).ToOffset(TimeSpan.FromHours(-5)).ToString("O", CultureInfo.InvariantCulture);
        var refused = await SendAsync(w.Admin, HttpMethod.Post, "v1/workflow/routes",
            new { documentType = General, scopeUnitId = w.Root, name = "مسار قديم", steps = new[] { Step("الكل", "0") }, effectiveFrom = past });
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "workflow.effective_in_past"), (refused.Status, refused.Code));
        Assert.Equal(0L, await CountAsync(w.Tenant.Schema, "approval_routes"));
    }

    [Fact]
    public async Task What_is_written_reads_back_equal_and_the_exception_event_carries_the_due_instant_at_offset_zero()
    {
        var w = await WorldAsync();
        await DefineAsync(w, Step("لا أحد", "0"));
        var sent = await RequestAsync(w.Admin, w.Root, "300");
        var requested = sent.Body.GetProperty("approval").GetProperty("request").GetProperty("requestedAt").GetDateTimeOffset();
        Assert.Equal(0L, requested.UtcTicks % 10);
        var item = Assert.Single((await SendAsync(w.Admin, HttpMethod.Get, "v1/workflow/exceptions")).Body.GetProperty("exceptions").EnumerateArray());
        var due = item.GetProperty("dueAt").GetDateTimeOffset();
        Assert.Equal(TimeSpan.FromDays(2), due - requested);

        await using var written = fx.Pg.Admin.CreateCommand($"SELECT requested_at FROM {w.Tenant.Schema}.approval_requests");
        Assert.Equal(requested, Assert.IsType<DateTime>(await written.ExecuteScalarAsync(Ct)).ToUniversalTime());

        await using var outbox = fx.Pg.Admin.CreateCommand($"SELECT payload::text FROM {w.Tenant.Schema}.outbox WHERE event_type = 'workflow.exception.raised'");
        var payload = Assert.IsType<string>(await outbox.ExecuteScalarAsync(Ct));
        Assert.Contains("+00:00", payload, StringComparison.Ordinal);
        var raised = JsonSerializer.Deserialize<ExceptionRaisedV1>(payload, Web)!;
        Assert.Equal(due, raised.DueAt);
        Assert.Equal(1, raised.SchemaVersion);
    }

    [Fact]
    public async Task The_inbox_cursor_pages_by_instant_without_skipping_or_repeating()
    {
        var w = await WorldAsync();
        await DefineAsync(w, Step("الكل", "0"));
        var ids = new List<Guid>();
        for (var i = 0; i < 5; i++)
        {
            var sent = await RequestAsync(w.Admin, w.Root, "10");
            ids.Add(sent.Body.GetProperty("approval").GetProperty("request").GetProperty("id").GetGuid());
        }

        var store = fx.Api.Services.GetRequiredService<IWorkflowStore>();
        var units = fx.Api.Services.GetRequiredService<IUnitOfWorkFactory>();
        await using var unit = await units.BeginAsync(new HttpCommandContext(w.Tenant.Id, "system:test", null, "corr-cursor"), Ct);
        var seen = new List<Guid>();
        InboxCursor? after = null;
        for (var page = 0; page < 5; page++)
        {
            var rows = await store.OpenRequestsAsync(unit, Guid.NewGuid(), [new RoleGrant("approver", w.Root)], after, 2, Ct);
            seen.AddRange(rows.Select(r => r.Request.Id));
            if (rows.Count < 2)
            {
                break;
            }

            after = InboxCursor.After(rows[^1].Request);
        }

        Assert.Equal(ids.Order().ToList(), seen.Order().ToList());
        Assert.Equal(seen.Count, seen.Distinct().Count());
    }
}
