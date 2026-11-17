using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Estr.ApiClient;
using Estr.Persistence;
using Estr.Platform.Audit.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using static Estr.IntegrationTests.ApiCalls;

namespace Estr.IntegrationTests;

/// <summary>Slice 11: an audit log that names the session, answers "what was done in my name", and catches tampering (ADR-020).</summary>
public sealed class AuditTests(DatabaseFixture fx)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task ExecAsync(string sql)
    {
        await using var cmd = fx.Pg.Admin.CreateCommand(sql);
        await cmd.ExecuteNonQueryAsync(Ct);
    }

    /// <summary>A signed-in device client of a new user in the tenant, with a recognisable user agent.</summary>
    private async Task<(HttpClient Http, Guid SessionId)> SignInAsync(string host, string username)
    {
        await fx.EnsureUserAsync(host, username, DatabaseFixture.TestPassword);
        using var raw = fx.Client(host);
        raw.DefaultRequestHeaders.UserAgent.ParseAdd("EstrTest/11.0");
        var answer = await raw.PostAsJsonAsync("v1/identity/sessions", new { username, password = DatabaseFixture.TestPassword, client = "device" }, Ct);
        answer.EnsureSuccessStatusCode();
        var body = await answer.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var http = fx.Client(host);
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body.GetProperty("deviceToken").GetString());
        return (http, body.GetProperty("sessionId").GetGuid());
    }

    [Fact]
    public async Task Every_new_line_names_its_session_and_editing_the_session_breaks_the_chain()
    {
        var t = await NewTenantAsync(fx, "aud");
        var (http, session) = await SignInAsync(Host(t), "writerx");
        var ping = await SendAsync(http, HttpMethod.Post, "v1/diagnostics/pings", new { message = "من الجهاز" });
        Assert.Equal(HttpStatusCode.Created, ping.Status);

        await using (var cmd = fx.Pg.Admin.CreateCommand($"SELECT action, hash_version, session_id FROM {t.Schema}.audit_log WHERE actor LIKE 'user:%' ORDER BY seq"))
        await using (var r = await cmd.ExecuteReaderAsync(Ct))
        {
            var rows = new List<(string, short, Guid?)>();
            while (await r.ReadAsync(Ct))
            {
                rows.Add((r.GetString(0), r.GetInt16(1), r.IsDBNull(2) ? null : r.GetGuid(2)));
            }

            Assert.Equal([("identity.login.succeeded", (short)2, (Guid?)session), ("diagnostics.ping.create", (short)2, (Guid?)session)], rows);
        }

        Assert.Empty(await fx.Pg.Migrator.VerifyAuditChainAsync(t.Schema, Ct));

        // A database owner who switches off the guard and moves the line to another session is caught by the hash.
        await ExecAsync($"""
            ALTER TABLE {t.Schema}.audit_log DISABLE TRIGGER audit_log_append_only;
            UPDATE {t.Schema}.audit_log SET session_id = gen_random_uuid() WHERE action = 'diagnostics.ping.create';
            ALTER TABLE {t.Schema}.audit_log ENABLE TRIGGER audit_log_append_only;
            """);
        var finding = Assert.Single(await fx.Pg.Migrator.VerifyAuditChainAsync(t.Schema, Ct));
        Assert.Contains("content", finding.Problem, StringComparison.Ordinal);
    }

    [Fact]
    public async Task What_was_done_in_my_name_shows_my_sign_ins_my_actions_and_failed_tries_on_my_name_only()
    {
        var t = await NewTenantAsync(fx, "aud");
        var (me, _) = await SignInAsync(Host(t), "ownerx");
        await SendAsync(me, HttpMethod.Post, "v1/diagnostics/pings", new { message = "عملي" });
        using (var thief = fx.Client(Host(t)))
        {
            await thief.PostAsJsonAsync("v1/identity/sessions", new { username = "OwnerX", password = "wrong-password-2026", client = "device" }, Ct);
        }

        var (other, _) = await SignInAsync(Host(t), "otherx");
        await SendAsync(other, HttpMethod.Post, "v1/diagnostics/pings", new { message = "ليس لي" });

        var mine = await SendAsync(me, HttpMethod.Get, "v1/audit/mine?days=7");
        Assert.Equal(HttpStatusCode.OK, mine.Status);
        Assert.Equal(1, mine.Body.GetProperty("signIns").GetInt32());
        Assert.Equal(1, mine.Body.GetProperty("failedSignIns").GetInt32());
        Assert.Equal(1, mine.Body.GetProperty("changes").GetInt32());
        var lines = mine.Body.GetProperty("lines").EnumerateArray().ToList();
        // Newest first: the failed try on my name came after my ping.
        Assert.Equal(["identity.login.failed", "diagnostics.ping.create", "identity.login.succeeded"], lines.Select(l => l.GetProperty("action").GetString()));
        Assert.Equal("محاولة دخول فاشلة", lines[0].GetProperty("actionName").GetString());
        Assert.Equal(JsonValueKind.Null, lines[0].GetProperty("device").ValueKind);
        Assert.Equal("إشارة فحص الاتصال", lines[1].GetProperty("actionName").GetString());
        var device = lines[1].GetProperty("device");
        Assert.Equal("device", device.GetProperty("kind").GetString());
        Assert.Equal("EstrTest/11.0", device.GetProperty("agent").GetString());
        Assert.DoesNotContain(lines, l => l.GetProperty("data").ToString().Contains("ليس لي", StringComparison.Ordinal));

        Assert.Equal("audit.days_invalid", (await SendAsync(me, HttpMethod.Get, "v1/audit/mine?days=365")).Code);
    }

    [Fact]
    public async Task The_whole_log_is_for_holders_of_the_audit_permission()
    {
        var t = await NewTenantAsync(fx, "aud");
        using var admin = await fx.AdminHttpAsync(Host(t));
        var (clerk, _) = await SignInAsync(Host(t), "clerkx");
        Assert.Equal("access.denied", (await SendAsync(clerk, HttpMethod.Get, "v1/audit/lines")).Code);
        Assert.Equal("access.denied", (await SendAsync(clerk, HttpMethod.Post, "v1/audit/integrity/checks")).Code);

        for (var i = 0; i < 3; i++)
        {
            await SendAsync(admin, HttpMethod.Post, "v1/diagnostics/pings", new { message = "سطر " + i });
        }

        var page = await SendAsync(admin, HttpMethod.Get, "v1/audit/lines?entity=ping&limit=2");
        Assert.Equal(HttpStatusCode.OK, page.Status);
        var first = page.Body.GetProperty("lines").EnumerateArray().ToList();
        Assert.Equal(2, first.Count);
        Assert.True(first[0].GetProperty("seq").GetInt64() > first[1].GetProperty("seq").GetInt64());
        Assert.Equal("مستخدم الاختبار sysadmin", first[0].GetProperty("actorName").GetString());
        var next = page.Body.GetProperty("nextBeforeSeq").GetInt64();
        var rest = (await SendAsync(admin, HttpMethod.Get, $"v1/audit/lines?entity=ping&limit=2&beforeSeq={next}")).Body.GetProperty("lines");
        Assert.Equal(1, rest.GetArrayLength());
        Assert.Equal("audit.limit_invalid", (await SendAsync(admin, HttpMethod.Get, "v1/audit/lines?limit=1000")).Code);
        Assert.Equal(0, (await SendAsync(admin, HttpMethod.Get, "v1/audit/lines?action=organization%25")).Body.GetProperty("lines").GetArrayLength());

        // An auditor reads and checks, and changes nothing.
        await SendAsync(admin, HttpMethod.Post, "v1/access/assignments", new
        {
            username = "clerkx", roleCode = "auditor",
            unitId = (await SendAsync(admin, HttpMethod.Get, "v1/organization/tree")).Body.GetProperty("root").GetProperty("id").GetGuid(),
        });
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(clerk, HttpMethod.Get, "v1/audit/lines?limit=5")).Status);
        Assert.Equal("access.denied", (await SendAsync(clerk, HttpMethod.Post, "v1/organization/units", new { code = "P-9", name = "x", kind = "project" })).Code);
    }

    [Fact]
    public async Task A_check_on_request_verifies_the_chain_and_is_itself_recorded()
    {
        var t = await NewTenantAsync(fx, "aud");
        using var admin = await fx.AdminHttpAsync(Host(t));
        var check = await SendAsync(admin, HttpMethod.Post, "v1/audit/integrity/checks");
        Assert.Equal(HttpStatusCode.OK, check.Status);
        Assert.True(check.Body.GetProperty("ok").GetBoolean());
        Assert.False(check.Body.GetProperty("anchoring").GetBoolean());
        Assert.True(check.Body.GetProperty("linesChecked").GetInt64() >= 2);

        var runs = (await SendAsync(admin, HttpMethod.Get, "v1/audit/integrity/checks")).Body.GetProperty("runs");
        Assert.Equal(check.Body.GetProperty("runId").GetGuid(), runs[0].GetProperty("id").GetGuid());
        var recorded = (await SendAsync(admin, HttpMethod.Get, "v1/audit/lines?action=audit.integrity")).Body.GetProperty("lines");
        Assert.Equal("فحص سلامة سجل التدقيق", recorded[0].GetProperty("actionName").GetString());

        await ExecAsync($$"""
            ALTER TABLE {{t.Schema}}.audit_log DISABLE TRIGGER audit_log_append_only;
            UPDATE {{t.Schema}}.audit_log SET data = '{"forged":true}' WHERE seq = 1;
            ALTER TABLE {{t.Schema}}.audit_log ENABLE TRIGGER audit_log_append_only;
            """);
        var broken = await SendAsync(admin, HttpMethod.Post, "v1/audit/integrity/checks");
        Assert.False(broken.Body.GetProperty("ok").GetBoolean());
        Assert.Contains(broken.Body.GetProperty("findings").EnumerateArray(), f => f.GetProperty("subject").GetString() == $"{t.Schema}#1");
    }

    [Fact]
    public async Task Anchors_outside_the_database_catch_a_rewrite_that_the_chain_alone_accepts()
    {
        var root = Path.Combine(Path.GetTempPath(), "estr-anchors-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var keyFile = Path.Combine(root, "key.pem");
        using (var key = AuditAnchorKey.Create())
        {
            await File.WriteAllTextAsync(keyFile, key.ExportPrivatePem(), Ct);
        }

        await using var api = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("ConnectionStrings:App", fx.Pg.AppConnectionString);
            b.UseSetting("Estr:Outbox:Worker", "false");
            b.UseSetting("Estr:Audit:Worker", "false");
            b.UseSetting("Estr:Identity:Pbkdf2Iterations", DatabaseFixture.TestIterations);
            b.UseSetting("Estr:Audit:AnchorDirectory", Path.Combine(root, "anchors"));
            b.UseSetting("Estr:Audit:AnchorKeyFile", keyFile);
            b.UseEnvironment("Testing");
        });
        try
        {
            var t = await NewTenantAsync(fx, "anc");
            await fx.EnsureUserAsync(Host(t), "bossx", DatabaseFixture.TestPassword, api.Services);
            var client = new EstrApiClient(api.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri($"http://{Host(t)}/") }));
            await client.SignInAsync("bossx", DatabaseFixture.TestPassword, Ct);
            for (var i = 0; i < 4; i++)
            {
                await client.CreatePingAsync("قبل التثبيت " + i, Guid.NewGuid().ToString(), Ct);
            }

            var integrity = api.Services.GetRequiredService<AuditIntegrity>();
            var first = await integrity.DailyAsync(t, Ct);
            Assert.True(first.Ok);
            Assert.True(first.Anchoring);
            Assert.Equal(first.HeadSeq, first.AnchoredSeq);
            var second = await integrity.DailyAsync(t, Ct);
            Assert.True(second.Ok);
            Assert.Equal(1, second.AnchorsChecked);
            Assert.Equal(first.HeadSeq + 1, second.AnchoredSeq); // the first run's own audit line

            // The owner edits line 3 and recomputes every hash and the head: the chain agrees with itself again.
            await RewriteFromAsync(t, 3, "{\"message\":\"مزوّر\"}");
            Assert.Empty(await fx.Pg.Migrator.VerifyAuditChainAsync(t.Schema, Ct));

            var caught = await integrity.DailyAsync(t, Ct);
            Assert.False(caught.Ok);
            Assert.Null(caught.AnchoredSeq);
            Assert.Equal(2, caught.Findings.Count(f => f.Area == "anchor" && f.Problem.Contains("rewritten", StringComparison.Ordinal)));
            using var publicKey = AuditAnchorKey.FromPemFile(keyFile);
            var migratorView = await fx.Pg.Migrator.VerifyAnchorsAsync(new AuditAnchorDirectory(Path.Combine(root, "anchors")), publicKey, anchorWhenClean: false, default, TextWriter.Null, Ct);
            Assert.Contains(migratorView, f => f.Subject.StartsWith(t.Schema, StringComparison.Ordinal) && f.Problem.Contains("rewritten", StringComparison.Ordinal));

            // Hiding the evidence by deleting an anchor file: the runs remember what they anchored.
            var oldest = Directory.GetFiles(Path.Combine(root, "anchors", t.Code)).Order(StringComparer.Ordinal).First();
            File.Delete(oldest);
            var hidden = await integrity.DailyAsync(t, Ct);
            Assert.Contains(hidden.Findings, f => f.Area == "anchor" && f.Problem.Contains("missing", StringComparison.Ordinal) && f.Subject.EndsWith("#" + first.AnchoredSeq, StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task A_key_that_can_only_check_never_anchors_and_says_so()
    {
        var root = Path.Combine(Path.GetTempPath(), "estr-anchors-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var pubFile = Path.Combine(root, "key.pub.pem");
        using (var key = AuditAnchorKey.Create())
        {
            await File.WriteAllTextAsync(pubFile, key.ExportPublicPem(), Ct);
        }

        await using var api = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("ConnectionStrings:App", fx.Pg.AppConnectionString);
            b.UseSetting("Estr:Outbox:Worker", "false");
            b.UseSetting("Estr:Audit:Worker", "false");
            b.UseSetting("Estr:Audit:AnchorDirectory", Path.Combine(root, "anchors"));
            b.UseSetting("Estr:Audit:AnchorKeyFile", pubFile);
            b.UseEnvironment("Testing");
        });
        try
        {
            var t = await NewTenantAsync(fx, "pub");
            var report = await api.Services.GetRequiredService<AuditIntegrity>().DailyAsync(t, Ct);
            Assert.False(report.Ok);
            Assert.Null(report.AnchoredSeq);
            Assert.Contains(report.Findings, f => f.Problem.Contains("no private part", StringComparison.Ordinal));
            Assert.False(Directory.Exists(Path.Combine(root, "anchors", t.Code)));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task A_flood_of_failed_tries_on_my_name_cannot_push_my_sign_ins_out_of_view()
    {
        var t = await NewTenantAsync(fx, "fld");
        var (me, _) = await SignInAsync(Host(t), "victimx");
        using (var attacker = fx.Client(Host(t)))
        {
            for (var i = 0; i < 230; i++)
            {
                using var _ = await attacker.PostAsJsonAsync("v1/identity/sessions", new { username = "victimx", password = "not-the-password-" + i, client = "device" }, Ct);
            }
        }

        var mine = (await SendAsync(me, HttpMethod.Get, "v1/audit/mine?days=1")).Body;
        Assert.Equal(1, mine.GetProperty("signIns").GetInt32());
        Assert.True(mine.GetProperty("failedSignIns").GetInt32() >= 230);
        Assert.True(mine.GetProperty("lockouts").GetInt32() >= 1);
        Assert.Equal("identity.login.succeeded", Assert.Single(mine.GetProperty("signInLines").EnumerateArray()).GetProperty("action").GetString());
        Assert.Equal(200, mine.GetProperty("lines").GetArrayLength());
    }

    /// <summary>What a database owner can do: switch off the guard, change a line, recompute every hash after it and the head.</summary>
    private async Task RewriteFromAsync(TenantInfo t, long seq, string data)
    {
        var q = Identifiers.Quote(t.Schema);
        await using var connection = await fx.Pg.Admin.OpenConnectionAsync(Ct);
        await using var tx = await connection.BeginTransactionAsync(Ct);
        var (lines, _) = await AuditLog.ReadChainAsync(connection, tx, q + ".", t.Id.Value, Ct);
        await using (var off = new Npgsql.NpgsqlCommand($"ALTER TABLE {q}.audit_log DISABLE TRIGGER audit_log_append_only", connection, tx))
        {
            await off.ExecuteNonQueryAsync(Ct);
        }

        var prev = lines.First(l => l.Seq == seq).PrevHash;
        foreach (var line in lines.Where(l => l.Seq >= seq))
        {
            var changed = (line.Seq == seq ? line with { Data = data } : line) with { PrevHash = prev };
            changed = changed with { Hash = AuditChain.Hash(changed) };
            await using var update = new Npgsql.NpgsqlCommand($"UPDATE {q}.audit_log SET data = @d, prev_hash = @p, hash = @h WHERE seq = @s", connection, tx);
            update.Parameters.AddWithValue("d", changed.Data);
            update.Parameters.AddWithValue("p", changed.PrevHash);
            update.Parameters.AddWithValue("h", changed.Hash);
            update.Parameters.AddWithValue("s", changed.Seq);
            await update.ExecuteNonQueryAsync(Ct);
            prev = changed.Hash;
        }

        await using (var head = new Npgsql.NpgsqlCommand($"UPDATE {q}.audit_chain_head SET last_hash = @h", connection, tx))
        {
            head.Parameters.AddWithValue("h", prev);
            await head.ExecuteNonQueryAsync(Ct);
        }

        await using (var on = new Npgsql.NpgsqlCommand($"ALTER TABLE {q}.audit_log ENABLE TRIGGER audit_log_append_only", connection, tx))
        {
            await on.ExecuteNonQueryAsync(Ct);
        }

        await tx.CommitAsync(Ct);
    }
}
