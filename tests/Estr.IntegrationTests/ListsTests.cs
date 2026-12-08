using System.Net;
using Estr.Application;
using Estr.Kernel;
using Estr.Persistence;
using Estr.Platform.Lists.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using static Estr.IntegrationTests.ApiCalls;

namespace Estr.IntegrationTests;

/// <summary>Slice 12: choice lists at three levels; what a user adds never breaks the system (docs/business-rules/lists.md).</summary>
public sealed class ListsTests(DatabaseFixture fx)
{
    private const string Reasons = "contracts.cancellation_reason";
    private const string Fuel = "fleet.fuel_policy";
    private const string Constraints = "site.constraint_type";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static DateOnly Today => BusinessDate.Today(TimeProvider.System);

    private static string Day(DateOnly d) => d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private async Task<(TenantInfo Tenant, HttpClient Admin)> TenantAsync(string prefix)
    {
        var t = await NewTenantAsync(fx, prefix);
        return (t, await fx.AdminHttpAsync(Host(t)));
    }

    private static Task<ApiAnswer> AddAsync(HttpClient by, string list, object body, string? key = null) =>
        SendAsync(by, HttpMethod.Post, $"v1/lists/{list}/items", body, key);

    private static async Task<List<string?>> CodesAsync(HttpClient by, string list, string query = "") =>
        (await SendAsync(by, HttpMethod.Get, $"v1/lists/{list}{query}")).Body.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("code").GetString()).ToList();

    /// <summary>D105 (owner, 2026-12-09): 100 visible characters fit even when vowel marks double the code points.</summary>
    [Fact]
    public async Task A_voweled_name_of_one_hundred_letters_is_stored()
    {
        var (_, admin) = await TenantAsync("lstv");
        var voweled = string.Concat(Enumerable.Repeat("بِ", 100));
        var added = await AddAsync(admin, Constraints, new { name = voweled });
        Assert.Equal(HttpStatusCode.Created, added.Status);
        Assert.Equal("lists.name_invalid", (await AddAsync(admin, Constraints, new { name = voweled + "بِ" })).Code);
    }

    [Fact]
    public async Task A_new_tenant_has_the_product_lists_at_their_levels()
    {
        var (_, admin) = await TenantAsync("lst");
        var lists = (await SendAsync(admin, HttpMethod.Get, "v1/lists")).Body.GetProperty("lists").EnumerateArray().ToList();
        Assert.Equal([Reasons, Fuel, Constraints], lists.Select(l => l.GetProperty("list").GetProperty("code").GetString()));
        var fuel = lists.Single(l => l.GetProperty("list").GetProperty("code").GetString() == Fuel);
        Assert.Equal("system", fuel.GetProperty("list").GetProperty("level").GetString());
        Assert.False(fuel.GetProperty("list").GetProperty("canAddItems").GetBoolean());
        Assert.Equal(3, fuel.GetProperty("inForce").GetInt32());
        Assert.True(lists.Single(l => l.GetProperty("list").GetProperty("code").GetString() == Reasons).GetProperty("list").GetProperty("behaviorRequired").GetBoolean());

        Assert.Equal(["client_decision", "funding", "scope_change", "dispute", "force_majeure"], await CodesAsync(admin, Reasons));
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(admin, HttpMethod.Get, "v1/lists/no.such_list")).Status);
    }

    [Fact]
    public async Task What_a_user_adds_never_breaks_the_system()
    {
        var (t, admin) = await TenantAsync("lsg");

        // 1. The tenant's item lands in its own namespace and behaves like a product item, so code acting on reasons still works.
        var added = await AddAsync(admin, Reasons, new { code = "funding", name = "تعثر تمويل المالك", behavesLike = "funding" });
        Assert.Equal(HttpStatusCode.Created, added.Status);
        Assert.Equal("x_funding", added.Body.GetProperty("code").GetString());
        Assert.Equal("funding", added.Body.GetProperty("behavior").GetString());
        Assert.Equal("lists.behavior_required", (await AddAsync(admin, Reasons, new { name = "سبب بلا سلوك" })).Code);

        var lists = fx.Api.Services.GetRequiredService<IChoiceLists>();
        var factory = fx.Api.Services.GetRequiredService<IUnitOfWorkFactory>();
        await using (var unit = await factory.BeginAsync(new SystemContext(t.Id, "test"), Ct))
        {
            var mine = await lists.ResolveAsync(unit, Reasons, "x_funding", Today, Ct);
            Assert.Equal(("funding", false), (mine.Behavior, mine.IsProduct));
            Assert.Equal("funding", (await lists.ResolveAsync(unit, Reasons, "funding", Today, Ct)).Behavior);
        }

        // 2. A later product release adds an item: its code cannot collide with anything a tenant added.
        await AsMigrationAsync(t, $"INSERT INTO choice_items (tenant_id, list_code, code, name, sort_order, origin, valid_from, created_at, created_by) VALUES ('{t.Id}', '{Reasons}', 'late_payment', 'تأخر الدفعات', 60, 'product', DATE '2000-01-01', now(), 'system:migration')");
        Assert.Contains("late_payment", await CodesAsync(admin, Reasons));
        Assert.Contains("x_funding", await CodesAsync(admin, Reasons));

        // 3. The application cannot write in the product's namespace or rewrite the product's items, even bypassing the API.
        string asUser;
        await using (var who = fx.Pg.Admin.CreateCommand($"SELECT id::text FROM {t.Schema}.users WHERE username = 'sysadmin'"))
        {
            asUser = (string)(await who.ExecuteScalarAsync(Ct))!;
        }

        Assert.Equal(PostgresErrorCodes.CheckViolation, await AppSqlStateAsync(t, asUser,
            $"INSERT INTO choice_items (tenant_id, list_code, code, name, origin, valid_from, created_at, created_by) VALUES ('{t.Id}', '{Constraints}', 'weather', 'طقس', 'tenant', current_date, now(), 'x')"));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await AppSqlStateAsync(t, asUser,
            $"INSERT INTO choice_items (tenant_id, list_code, code, name, origin, valid_from, created_at, created_by) VALUES ('{t.Id}', '{Constraints}', 'weather', 'طقس', 'product', current_date, now(), 'x')"));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await AppSqlStateAsync(t, asUser, $"UPDATE choice_items SET name = 'مغيَّر' WHERE list_code = '{Fuel}' AND code = 'company'"));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await AppSqlStateAsync(t, asUser, $"UPDATE choice_items SET code = 'x_moved' WHERE list_code = '{Reasons}' AND code = 'x_funding'"));
        var renamed = await Assert.ThrowsAsync<PostgresException>(() => AsMigrationAsync(t, $"UPDATE choice_items SET code = 'x_moved' WHERE list_code = '{Reasons}' AND code = 'x_funding'"));
        Assert.Equal(PostgresErrorCodes.CheckViolation, renamed.SqlState);
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await AppSqlStateAsync(t, asUser, $"DELETE FROM choice_items WHERE list_code = '{Reasons}' AND code = 'x_funding'"));

        // 4. Through the API: nothing joins a system list and nothing of the product changes.
        Assert.Equal("lists.system_list", (await AddAsync(admin, Fuel, new { name = "نصف ونصف" })).Code);
        Assert.Equal("lists.product_item_fixed", (await SendAsync(admin, HttpMethod.Put, $"v1/lists/{Reasons}/items/funding", new { name = "مغيَّر" })).Code);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(admin, HttpMethod.Put, $"v1/lists/{Reasons}/items/x_nothing", new { name = "س" })).Status);

        // 5. And the database still says all is well.
        Assert.DoesNotContain(await fx.Pg.Migrator.VerifyInvariantsAsync(t.Schema, Ct), f => f.Area.Contains("lists", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_ended_item_stays_readable_for_what_used_it_and_is_refused_for_new_choices()
    {
        var (t, admin) = await TenantAsync("lse");
        var item = await AddAsync(admin, Constraints, new { name = "طقس", sortOrder = 80 });
        var code = item.Body.GetProperty("code").GetString()!;
        Assert.Equal("x_1", code);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(admin, HttpMethod.Get, $"v1/lists/{Constraints}/items/{code}")).Status);

        var end = Today.AddDays(1);
        var ended = await SendAsync(admin, HttpMethod.Put, $"v1/lists/{Constraints}/items/{code}", new { name = "طقس", sortOrder = 80, validTo = Day(end) });
        Assert.Equal(HttpStatusCode.OK, ended.Status);
        Assert.Equal("lists.item_not_in_force", (await SendAsync(admin, HttpMethod.Get, $"v1/lists/{Constraints}/items/{code}?on={Day(end)}")).Code);
        Assert.DoesNotContain(code, await CodesAsync(admin, Constraints, $"?on={Day(end)}"));
        Assert.Contains(code, await CodesAsync(admin, Constraints, $"?on={Day(end)}&all=true"));
        Assert.Contains(code, await CodesAsync(admin, Constraints));

        var lists = fx.Api.Services.GetRequiredService<IChoiceLists>();
        await using (var unit = await fx.Api.Services.GetRequiredService<IUnitOfWorkFactory>().BeginAsync(new SystemContext(t.Id, "test"), Ct))
        {
            Assert.Equal("طقس", (await lists.DescribeAsync(unit, Constraints, code, Ct))!.Name);
            Assert.Null(await lists.DescribeAsync(unit, Constraints, "x_never", Ct));
            Assert.Equal("lists.item_not_in_force", (await Assert.ThrowsAsync<DomainException>(() => lists.ResolveAsync(unit, Constraints, code, end, Ct))).Code);
        }

        Assert.Equal("lists.end_in_past", (await SendAsync(admin, HttpMethod.Put, $"v1/lists/{Constraints}/items/{code}", new { name = "طقس", validTo = Day(Today.AddDays(-1)) })).Code);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(admin, HttpMethod.Put, $"v1/lists/{Constraints}/items/{code}", new { name = "أحوال الطقس", validTo = (string?)null })).Status);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(admin, HttpMethod.Get, $"v1/lists/{Constraints}/items/{code}?on={Day(end)}")).Status);

        var later = await AddAsync(admin, Constraints, new { name = "اعتماد الاستشاري", validFrom = Day(Today.AddDays(3)) });
        Assert.Equal("upcoming", later.Body.GetProperty("state").GetString());
        var early = await SendAsync(admin, HttpMethod.Get, $"v1/lists/{Constraints}/items/{later.Body.GetProperty("code").GetString()}");
        Assert.Equal("lists.item_not_in_force", early.Code);
        Assert.Equal("lists.start_in_past", (await AddAsync(admin, Constraints, new { name = "قديم", validFrom = Day(Today.AddDays(-1)) })).Code);
    }

    [Fact]
    public async Task A_tenant_makes_its_own_lists_whose_items_carry_no_behaviour()
    {
        var (_, admin) = await TenantAsync("lsu");
        var list = await SendAsync(admin, HttpMethod.Post, "v1/lists", new { code = "vendor_class", name = "فئات الموردين" });
        Assert.Equal(HttpStatusCode.Created, list.Status);
        Assert.Equal(("x_vendor_class", "user"), (list.Body.GetProperty("code").GetString(), list.Body.GetProperty("level").GetString()));
        Assert.Equal("lists.code_taken", (await SendAsync(admin, HttpMethod.Post, "v1/lists", new { code = "x_vendor_class", name = "مكرر" })).Code);

        Assert.Equal(HttpStatusCode.Created, (await AddAsync(admin, "x_vendor_class", new { code = "local", name = "محلي" })).Status);
        Assert.Equal("lists.name_taken", (await AddAsync(admin, "x_vendor_class", new { name = "  محلي " })).Code);
        Assert.Equal("lists.behavior_not_applicable", (await AddAsync(admin, "x_vendor_class", new { name = "دولي", behavesLike = "funding" })).Code);
        Assert.Equal(["x_local"], await CodesAsync(admin, "x_vendor_class"));
    }

    [Fact]
    public async Task Everyone_reads_lists_and_only_whoever_looks_after_them_changes_them()
    {
        var (t, admin) = await TenantAsync("lsp");
        await fx.EnsureUserAsync(Host(t), "clerkx", DatabaseFixture.TestPassword);
        using var clerk = await fx.UserHttpAsync(Host(t), "clerkx");
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(clerk, HttpMethod.Get, $"v1/lists/{Reasons}")).Status);
        Assert.Equal("access.denied", (await AddAsync(clerk, Constraints, new { name = "طقس" })).Code);
        Assert.Equal("access.denied", (await SendAsync(clerk, HttpMethod.Post, "v1/lists", new { name = "قائمتي" })).Code);

        var root = (await SendAsync(admin, HttpMethod.Get, "v1/organization/tree")).Body.GetProperty("root").GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Created, (await SendAsync(admin, HttpMethod.Post, "v1/access/assignments", new { username = "clerkx", roleCode = "reference_data_manager", unitId = root })).Status);
        using var keeper = await fx.UserHttpAsync(Host(t), "clerkx");
        var key = Guid.NewGuid().ToString();
        var first = await AddAsync(keeper, Constraints, new { name = "طقس" }, key);
        var again = await AddAsync(keeper, Constraints, new { name = "طقس" }, key);
        Assert.Equal(HttpStatusCode.Created, first.Status);
        Assert.True(again.Replayed);
        Assert.Equal("idempotency.key_reused", (await AddAsync(admin, Constraints, new { name = "طقس" }, key)).Code);
        Assert.Single(await CodesAsync(admin, Constraints, "?all=true"), c => c!.StartsWith("x_", StringComparison.Ordinal));
    }

    [Fact]
    public async Task One_tenants_items_are_invisible_to_another_and_verify_catches_a_broken_list()
    {
        var (a, adminA) = await TenantAsync("lsa");
        var (b, adminB) = await TenantAsync("lsb");
        Assert.Equal(HttpStatusCode.Created, (await AddAsync(adminA, Constraints, new { code = "weather", name = "طقس" })).Status);
        Assert.DoesNotContain("x_weather", await CodesAsync(adminB, Constraints, "?all=true"));
        Assert.Equal("lists.item_unknown", (await SendAsync(adminB, HttpMethod.Get, $"v1/lists/{Constraints}/items/x_weather")).Code);

        // What only the database owner could do, verify reports: a tenant item with no behaviour where the program needs one.
        await AsMigrationAsync(b, $"INSERT INTO choice_items (tenant_id, list_code, code, name, origin, valid_from, created_at, created_by) VALUES ('{b.Id}', '{Reasons}', 'x_bad', 'سبب ناقص', 'tenant', current_date, now(), 'owner')");
        var findings = await fx.Pg.Migrator.VerifyInvariantsAsync(b.Schema, Ct);
        Assert.Contains(findings, f => f.Area == "invariant lists.sql" && f.Problem.Contains("behaves like", StringComparison.Ordinal));
        Assert.DoesNotContain(await fx.Pg.Migrator.VerifyInvariantsAsync(a.Schema, Ct), f => f.Area == "invariant lists.sql");
    }

    /// <summary>Runs SQL in the tenant's schema the way a product migration does: as the owner, acting as 'system'.</summary>
    private async Task AsMigrationAsync(TenantInfo t, string sql)
    {
        await using var conn = await fx.Pg.Admin.OpenConnectionAsync(Ct);
        await using var tx = await conn.BeginTransactionAsync(Ct);
        await using (var set = new NpgsqlCommand("SELECT set_config('search_path', @s, true), set_config('app.tenant_id', @t, true), set_config('app.user_id', 'system', true)", conn, tx))
        {
            set.Parameters.AddWithValue("s", Identifiers.Quote(t.Schema));
            set.Parameters.AddWithValue("t", t.Id.ToString());
            await set.ExecuteNonQueryAsync(Ct);
        }

        await using (var cmd = new NpgsqlCommand(sql, conn, tx))
        {
            await cmd.ExecuteNonQueryAsync(Ct);
        }

        await tx.CommitAsync(Ct);
    }

    /// <summary>The SQLSTATE the application role gets for the statement, as a signed-in user; null if it ran.</summary>
    private async Task<string?> AppSqlStateAsync(TenantInfo t, string user, string sql)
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
