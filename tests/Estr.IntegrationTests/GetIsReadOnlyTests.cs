using System.Data;
using System.Net;
using System.Net.Http.Headers;
using Estr.Testing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using static Estr.IntegrationTests.ApiCalls;

namespace Estr.IntegrationTests;

// The platform schema is shared by all tenants of this database, so another test creating a tenant
// between snapshots would otherwise look like a GET side effect.
[CollectionDefinition(nameof(GetIsReadOnlyTests), DisableParallelization = true)]
public sealed class GetSnapshotsWithoutParallelTests;

[Collection(nameof(GetIsReadOnlyTests))]
public sealed class GetIsReadOnlyTests(DatabaseFixture fx)
{
    private const string DocumentType = "workflow.general_request";
    private const string Username = "getprobe";
    private const string ListCode = "x_read_probe";

    [Fact]
    public async Task FF29_every_GET_leaves_platform_and_tenant_tables_unchanged()
    {
        var ct = TestContext.Current.CancellationToken;
        var tenant = await NewTenantAsync(fx, "getprobe");
        var clock = new MutableTimeProvider(TimeProvider.System.GetUtcNow());
        await using var api = fx.Api.WithWebHostBuilder(builder =>
        {
            DatabaseFixture.ConfigureHermetic(builder, fx.Pg.AppConnectionString);
            builder.UseEnvironment("Development"); // Include the development-only OpenAPI GET.
            builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(clock));
        });
        var host = Host(tenant);
        await fx.EnsureUserAsync(host, Username, DatabaseFixture.TestPassword, api.Services);
        await fx.BootstrapRoleAsync(host, Username, "system_administrator", api.Services);
        using var http = api.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri($"https://{host}/"),
        });
        var login = await SendAsync(http, HttpMethod.Post, "/v1/identity/sessions",
            new { username = Username, password = DatabaseFixture.TestPassword, client = "device" });
        Assert.Equal(HttpStatusCode.OK, login.Status);
        var sessionId = login.Body.GetProperty("sessionId").GetGuid();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.Body.GetProperty("deviceToken").GetString());

        var mine = await SendAsync(http, HttpMethod.Get, "/v1/access/me");
        var catalog = await SendAsync(http, HttpMethod.Get, "/v1/access/permissions");
        Assert.Equal(HttpStatusCode.OK, mine.Status);
        Assert.Equal(HttpStatusCode.OK, catalog.Status);
        Assert.Equal(
            catalog.Body.GetProperty("permissions").EnumerateArray().Select(p => p.GetProperty("code").GetString()).Order(StringComparer.Ordinal),
            mine.Body.GetProperty("permissions").EnumerateArray().Select(p => p.GetString()).Order(StringComparer.Ordinal));

        var boundPaths = await SeedRouteValuesAsync(http);
        var source = api.Services.GetRequiredService<EndpointDataSource>();
        var gets = ApiRouteChecks.Methods(source).Where(r => r.Method == "GET").Select(r => r.Endpoint).ToArray();
        Assert.NotEmpty(gets);

        // No current route is excluded. A new parameterized GET must provide real inputs before this check can pass.
        var failures = new List<string>();
        foreach (var endpoint in gets)
        {
            var route = endpoint.RoutePattern.RawText ?? throw new InvalidOperationException("Missing GET route pattern.");
            if (!boundPaths.TryGetValue(route, out var path))
            {
                if (endpoint.RoutePattern.Parameters.Count > 0)
                {
                    failures.Add($"GET {route}: no fixture values for the route parameters.");
                    continue;
                }

                path = route;
            }

            // Exercise the allowed session touch while keeping the signed-in session inside its expiry limits.
            clock.Advance(TimeSpan.FromMinutes(1));
            var before = await SnapshotAsync(tenant.Schema, sessionId, ct);
            using var response = await http.GetAsync(path, ct);
            var after = await SnapshotAsync(tenant.Schema, sessionId, ct);
            foreach (var table in before.Keys.Union(after.Keys).Order(StringComparer.Ordinal))
            {
                if (before.GetValueOrDefault(table) != after.GetValueOrDefault(table))
                {
                    failures.Add($"GET {route}: changed {table}.");
                }
            }

            if (!response.IsSuccessStatusCode)
            {
                failures.Add($"GET {route} ({path}): HTTP {(int)response.StatusCode}.");
            }
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    private static async Task<Dictionary<string, string>> SeedRouteValuesAsync(HttpClient http)
    {
        var tree = await SendAsync(http, HttpMethod.Get, "/v1/organization/tree");
        Assert.Equal(HttpStatusCode.OK, tree.Status);
        var root = tree.Body.GetProperty("root").GetProperty("id").GetGuid();
        var ping = await CreateAsync(http, "/v1/diagnostics/pings", new { message = "فحص القراءة" });
        var list = await CreateAsync(http, "/v1/lists", new { code = "read_probe", name = "قائمة اختبار القراءة" });
        Assert.Equal(ListCode, list.Body.GetProperty("code").GetString());
        var item = await CreateAsync(http, $"/v1/lists/{ListCode}/items", new { code = "probe", name = "عنصر اختبار القراءة" });
        var itemCode = item.Body.GetProperty("code").GetString();

        var route = await CreateAsync(http, "/v1/workflow/routes", new
        {
            documentType = DocumentType, scopeUnitId = root, name = "مسار اختبار القراءة",
            steps = new[] { new { name = "المراجعة", roleCode = "approver", minAmount = "0" } },
        });
        var routeId = route.Body.GetProperty("route").GetProperty("id").GetGuid();
        var general = await CreateAsync(http, "/v1/workflow/general-requests", new { unitId = root, subject = "طلب اختبار القراءة" });
        var approval = general.Body.GetProperty("approval").GetProperty("request").GetProperty("id").GetGuid();
        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["/openapi/{documentName}.json"] = "/openapi/v1.json",
            ["/v1/access/units/{id:guid}/assignments"] = $"/v1/access/units/{root}/assignments",
            ["/v1/diagnostics/pings/{id:guid}"] = $"/v1/diagnostics/pings/{ping.Id}",
            ["/v1/lists/{code}"] = $"/v1/lists/{ListCode}",
            ["/v1/lists/{code}/items/{item}"] = $"/v1/lists/{ListCode}/items/{itemCode}",
            ["/v1/workflow/routes/{id:guid}"] = $"/v1/workflow/routes/{routeId}",
            ["/v1/workflow/requests/{id:guid}"] = $"/v1/workflow/requests/{approval}",
            ["/v1/workflow/general-requests/{id:guid}"] = $"/v1/workflow/general-requests/{general.Id}",
            ["/v1/workflow/preview"] = $"/v1/workflow/preview?documentType={DocumentType}&unitId={root}",
        };
    }

    private static async Task<ApiAnswer> CreateAsync(HttpClient http, string path, object body)
    {
        var answer = await SendAsync(http, HttpMethod.Post, path, body);
        Assert.True(answer.Status == HttpStatusCode.Created, $"Fixture POST {path}: HTTP {(int)answer.Status} {answer.Code}.");
        return answer;
    }

    private async Task<Dictionary<string, string>> SnapshotAsync(string tenantSchema, Guid sessionId, CancellationToken ct)
    {
        // The verifier uses the fixture owner to see even rows hidden from the API by RLS.
        await using var connection = await fx.Pg.Admin.OpenConnectionAsync(ct);
        await using var snapshot = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        await using (var readOnly = new NpgsqlCommand("SET TRANSACTION READ ONLY", connection, snapshot))
        {
            await readOnly.ExecuteNonQueryAsync(ct);
        }

        var tables = new List<(string Schema, string Name)>();
        await using (var list = new NpgsqlCommand(
            "SELECT schemaname, tablename FROM pg_catalog.pg_tables WHERE schemaname IN ('platform', @tenant)", connection, snapshot))
        {
            list.Parameters.AddWithValue("tenant", tenantSchema);
            await using var reader = await list.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                tables.Add((reader.GetString(0), reader.GetString(1)));
            }
        }

        Assert.Contains(tables, table => table.Schema == "platform");
        Assert.Contains(tables, table => table.Schema == tenantSchema);
        var fingerprints = new Dictionary<string, string>(StringComparer.Ordinal);
        using var identifiers = new NpgsqlCommandBuilder();
        foreach (var (schema, table) in tables)
        {
            var qualified = identifiers.QuoteIdentifier(schema) + "." + identifiers.QuoteIdentifier(table);
            // SessionAuthenticator may touch last_seen_at or set revoked_at and revoked_reason on expiry.
            // Only the calling session gets these exceptions. Expiry also appends an audit row, which is
            // still hashed in full because these requests use a live session.
            var callingSessions = schema == tenantSchema && table == "sessions";
            var row = callingSessions
                ? "CASE WHEN t.id = @session THEN to_jsonb(t) - ARRAY['last_seen_at', 'revoked_at', 'revoked_reason'] ELSE to_jsonb(t) END"
                : "to_jsonb(t)";
            await using var hash = new NpgsqlCommand($"""
                SELECT md5(COALESCE(string_agg(body, E'\n' ORDER BY body COLLATE "C"), ''))
                FROM (SELECT ({row})::text AS body FROM {qualified} AS t) AS rows
                """, connection, snapshot);
            if (callingSessions)
            {
                hash.Parameters.AddWithValue("session", sessionId);
            }

            fingerprints.Add($"{schema}.{table}", Assert.IsType<string>(await hash.ExecuteScalarAsync(ct)));
        }

        return fingerprints;
    }
}
