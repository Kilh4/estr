using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Estr.ApiClient;
using Estr.Persistence;
using Estr.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Estr.IntegrationTests;

/// <summary>Delivery plan phase 0 slice 2: ping.create from the HTTP edge to PostgreSQL, then the outbox and the audit trail.</summary>
public sealed class WalkingSkeletonTests(DatabaseFixture fx)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Ping_crosses_every_layer_and_lands_in_outbox_and_audit()
    {
        var client = await fx.SignedInAsync(PostgresFixture.ShabeelHost);
        var created = await client.CreatePingAsync("اختبار الهيكل الماشي", Guid.NewGuid().ToString(), Ct);

        Assert.False(created.Replayed);
        Assert.True(created.AuditSeq > 0);

        using var http = await fx.AuthorizedHttpAsync(PostgresFixture.ShabeelHost);
        var read = await http.GetFromJsonAsync<JsonElement>($"v1/diagnostics/pings/{created.Id}", Ct);
        Assert.Equal("اختبار الهيكل الماشي", read.GetProperty("message").GetString());
        Assert.Equal(created.AuditSeq, read.GetProperty("auditSeq").GetInt64());

        await using (var outbox = fx.Pg.Admin.CreateCommand("SELECT event_type, schema_version, payload->>'pingId' FROM t_shabeel.outbox WHERE payload->>'pingId' = @id"))
        {
            outbox.Parameters.AddWithValue("id", created.Id.ToString());
            await using var r = await outbox.ExecuteReaderAsync(Ct);
            Assert.True(await r.ReadAsync(Ct));
            Assert.Equal("diagnostics.ping.created", r.GetString(0));
            Assert.Equal(1, r.GetInt32(1));
        }

        var dispatcher = fx.Api.Services.GetRequiredService<OutboxDispatcher>();
        var delivered = await dispatcher.DispatchOnceAsync(fx.Pg.Shabeel, 100, Ct);
        Assert.True(delivered >= 1);
        // This ping's event, not the whole outbox: other test classes write to the same tenant in parallel (found 2026-11-17).
        await using (var pending = fx.Pg.Admin.CreateCommand("SELECT count(*) FROM t_shabeel.outbox WHERE dispatched_at IS NULL AND payload->>'pingId' = @id"))
        {
            pending.Parameters.AddWithValue("id", created.Id.ToString());
            Assert.Equal(0L, await pending.ExecuteScalarAsync(Ct));
        }

        Assert.Empty(await fx.Pg.Migrator.VerifyAuditChainAsync("t_shabeel", Ct));
    }

    [Fact]
    public async Task Same_key_same_body_returns_the_first_answer_without_a_second_effect()
    {
        var client = await fx.SignedInAsync(PostgresFixture.ShabeelHost);
        var key = Guid.NewGuid().ToString();
        var first = await client.CreatePingAsync("مرة واحدة فقط", key, Ct);
        var second = await client.CreatePingAsync("مرة واحدة فقط", key, Ct);

        Assert.True(second.Replayed);
        Assert.Equal(first.Id, second.Id);
        Assert.Equal(first.AuditSeq, second.AuditSeq);
        await using var count = fx.Pg.Admin.CreateCommand("SELECT count(*) FROM t_shabeel.ping WHERE message = 'مرة واحدة فقط'");
        Assert.Equal(1L, await count.ExecuteScalarAsync(Ct));
    }

    [Fact]
    public async Task Same_key_different_body_is_refused()
    {
        var client = await fx.SignedInAsync(PostgresFixture.ShabeelHost);
        var key = Guid.NewGuid().ToString();
        await client.CreatePingAsync("الأول", key, Ct);
        var ex = await Assert.ThrowsAsync<EstrApiException>(() => client.CreatePingAsync("مختلف", key, Ct));
        Assert.Equal(422, ex.Status);
        Assert.Equal("idempotency.key_reused", ex.Code);
    }

    [Fact]
    public async Task Concurrent_requests_with_one_key_create_one_ping()
    {
        var key = Guid.NewGuid().ToString();
        var clients = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => fx.SignedInAsync(PostgresFixture.ShabeelHost)));
        var tasks = clients.Select(c => c.CreatePingAsync("متزامن", key, Ct)).ToList();
        var results = await Task.WhenAll(tasks);
        Assert.Single(results.Select(r => r.Id).Distinct());
        Assert.Equal(7, results.Count(r => r.Replayed));
        await using var count = fx.Pg.Admin.CreateCommand("SELECT count(*) FROM t_shabeel.ping WHERE message = 'متزامن'");
        Assert.Equal(1L, await count.ExecuteScalarAsync(Ct));
    }

    [Fact]
    public async Task Missing_idempotency_key_is_refused_in_arabic()
    {
        using var http = await fx.AuthorizedHttpAsync(PostgresFixture.ShabeelHost);
        var response = await http.PostAsJsonAsync("v1/diagnostics/pings", new { message = "بلا مفتاح" }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("request.idempotency_key_missing", problem.GetProperty("code").GetString());
        Assert.Contains("Idempotency-Key", problem.GetProperty("detail").GetString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(201)]
    [InlineData(500)]
    public async Task Idempotency_key_length_is_bounded(int length)
    {
        // A key shorter than 8 or longer than 200 characters is refused and writes nothing (NpgsqlUnitOfWork.ClaimIdempotencyKeyAsync).
        var client = await fx.SignedInAsync(PostgresFixture.ShabeelHost);
        var key = new string('k', length);
        var message = "مفتاح بطول " + length + " " + Guid.NewGuid().ToString("N");
        var ex = await Assert.ThrowsAsync<EstrApiException>(() => client.CreatePingAsync(message, key, Ct));
        Assert.Equal(422, ex.Status);
        Assert.Equal("idempotency.key_invalid", ex.Code);

        await using var pings = fx.Pg.Admin.CreateCommand("SELECT count(*) FROM t_shabeel.ping WHERE message = @m");
        pings.Parameters.AddWithValue("m", message);
        Assert.Equal(0L, await pings.ExecuteScalarAsync(Ct));
        await using var keys = fx.Pg.Admin.CreateCommand("SELECT count(*) FROM t_shabeel.idempotency_keys WHERE key = @k");
        keys.Parameters.AddWithValue("k", key);
        Assert.Equal(0L, await keys.ExecuteScalarAsync(Ct));
    }

    [Theory]
    [InlineData(8)]
    [InlineData(200)]
    public async Task Idempotency_key_boundaries_8_and_200_are_accepted(int length)
    {
        var client = await fx.SignedInAsync(PostgresFixture.ShabeelHost);
        var key = Guid.NewGuid().ToString("N").PadRight(length, 'z')[..length];
        var message = "حد المفتاح " + length + " " + Guid.NewGuid().ToString("N");
        var created = await client.CreatePingAsync(message, key, Ct);
        Assert.False(created.Replayed);
        await using var pings = fx.Pg.Admin.CreateCommand("SELECT count(*) FROM t_shabeel.ping WHERE message = @m");
        pings.Parameters.AddWithValue("m", message);
        Assert.Equal(1L, await pings.ExecuteScalarAsync(Ct));
        await using var keys = fx.Pg.Admin.CreateCommand("SELECT count(*) FROM t_shabeel.idempotency_keys WHERE key = @k");
        keys.Parameters.AddWithValue("k", key);
        Assert.Equal(1L, await keys.ExecuteScalarAsync(Ct));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Empty_message_is_a_business_refusal(string message)
    {
        var client = await fx.SignedInAsync(PostgresFixture.ShabeelHost);
        var ex = await Assert.ThrowsAsync<EstrApiException>(() => client.CreatePingAsync(message, Guid.NewGuid().ToString(), Ct));
        Assert.Equal(422, ex.Status);
        Assert.Equal("diagnostics.ping.message_invalid", ex.Code);
    }

    [Fact]
    public async Task Too_long_message_is_refused()
    {
        var client = await fx.SignedInAsync(PostgresFixture.ShabeelHost);
        var ex = await Assert.ThrowsAsync<EstrApiException>(() => client.CreatePingAsync(new string('ب', 201), Guid.NewGuid().ToString(), Ct));
        Assert.Equal("diagnostics.ping.message_invalid", ex.Code);
    }

    [Fact]
    public async Task Ping_without_a_session_is_refused_with_401()
    {
        using var http = fx.Client(PostgresFixture.ShabeelHost);
        using var request = new HttpRequestMessage(HttpMethod.Post, "v1/diagnostics/pings") { Content = JsonContent.Create(new { message = "بلا دخول" }) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var response = await http.SendAsync(request, Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("identity.unauthenticated", problem.GetProperty("code").GetString());
    }

    [Fact]
    public async Task The_audit_actor_is_the_signed_in_user()
    {
        var client = await fx.SignedInAsync(PostgresFixture.ShabeelHost);
        var created = await client.CreatePingAsync("من الفاعل؟", Guid.NewGuid().ToString(), Ct);
        Assert.StartsWith("user:", created.CreatedBy, StringComparison.Ordinal);
        await using var cmd = fx.Pg.Admin.CreateCommand("SELECT a.actor = 'user:' || u.id::text FROM t_shabeel.audit_log a JOIN t_shabeel.users u ON u.username = 'tester' WHERE a.seq = @s");
        cmd.Parameters.AddWithValue("s", created.AuditSeq);
        Assert.Equal(true, await cmd.ExecuteScalarAsync(Ct));
    }

    [Fact]
    public async Task Unknown_host_answers_404()
    {
        using var http = fx.Client("nobody.estr.test");
        var response = await http.GetAsync($"v1/diagnostics/pings/{Guid.NewGuid()}", Ct);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("tenant.unknown_host", problem.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Health_endpoints_answer_without_a_tenant()
    {
        using var http = fx.Client("localhost");
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("health/live", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("health/ready", Ct)).StatusCode);
    }
}
