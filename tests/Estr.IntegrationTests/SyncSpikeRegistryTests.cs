using System.Text.Json;

namespace Estr.IntegrationTests;

/// <summary>
/// Self-tests of the operation registry, the effect writer and the envelope fingerprint (no database). The registry reads each kind's effect
/// shapes from its effect implementation and refuses, at build time: a money kind with merge_policy accept, a money kind whose effect does
/// anything but append facts or add deltas, any absolute-set effect, accept with a real dependency_check, and a kind with no effect. The writer
/// derives the shape of every statement from its SQL and refuses a shape the effect did not declare, so a declared shape cannot lie.
/// </summary>
public sealed class SyncSpikeRegistryTests
{
    private static readonly EffectShape[] MoneyShapes = [EffectShape.AppendFact, EffectShape.AdditiveDelta];

    [Fact]
    public void The_registered_kinds_break_no_rule_and_money_kinds_only_append_facts_or_add_deltas()
    {
        Assert.Empty(SyncSpikeRegistry.Violations(SyncSpikeRegistry.Kinds.Values, SyncSpikeEffects.All));
        Assert.All(SyncSpikeRegistry.Kinds.Values.Where(k => k.Money), k =>
        {
            Assert.NotEqual(SyncSpikeRegistry.Accept, k.MergePolicy);
            Assert.Subset(MoneyShapes.ToHashSet(), SyncSpikeEffects.Get(k.Kind).Shapes.ToHashSet());
        });

        // the two money kinds the old label called AdditiveDelta are append-only facts in their code
        Assert.Equal(new[] { EffectShape.AppendFact }, SyncSpikeEffects.Get("bank.payment").Shapes.Order());
        Assert.Equal(new[] { EffectShape.AppendFact }, SyncSpikeEffects.Get("approval.apply").Shapes.Order());
        Assert.Equal(MoneyShapes, SyncSpikeEffects.Get("commitment.add").Shapes.Order());
    }

    [Theory]
    [InlineData("commitment.accept", "budget_available", SyncSpikeRegistry.Accept, true, new[] { EffectShape.AppendFact, EffectShape.AdditiveDelta }, "money kind with merge_policy accept")]
    [InlineData("commitment.set_total", "budget_available", SyncSpikeRegistry.Reject, true, new[] { EffectShape.AbsoluteSet }, "money may only append facts or add deltas, never set")]
    [InlineData("payment.owned", "period_open", SyncSpikeRegistry.Reject, true, new[] { EffectShape.AppendFact, EffectShape.OwnedDocumentEdit }, "money may only append facts or add deltas, never set")]
    [InlineData("counter.set", "none", SyncSpikeRegistry.Accept, false, new[] { EffectShape.AbsoluteSet }, "absolute set effect is not registrable")]
    [InlineData("stock.blind", "stock_non_negative", SyncSpikeRegistry.Accept, false, new[] { EffectShape.AdditiveDelta }, "accept with a dependency_check")]
    public void An_unsafe_kind_cannot_be_registered(string kind, string check, string policy, bool money, EffectShape[] shapes, string expected)
    {
        var bad = new OperationKind(kind, check, policy, money, false);
        var effects = new Dictionary<string, EffectDefinition>(SyncSpikeEffects.All) { [kind] = new(kind, shapes.ToHashSet(), _ => Task.FromResult(EffectResult.None)) };

        var thrown = Assert.Throws<InvalidOperationException>(() => SyncSpikeRegistry.Build([.. SyncSpikeRegistry.Kinds.Values, bad], effects));

        Assert.Contains(expected, thrown.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_kind_without_an_effect_implementation_cannot_be_registered()
    {
        var thrown = Assert.Throws<InvalidOperationException>(() =>
            SyncSpikeRegistry.Build([.. SyncSpikeRegistry.Kinds.Values, new OperationKind("ghost.kind", "none", SyncSpikeRegistry.Accept, false, false)]));

        Assert.Contains("ghost.kind: no effect implementation", thrown.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("INSERT INTO payment VALUES (@o, @s, @p, @a)", EffectShape.AppendFact)]
    [InlineData("UPDATE budget_line SET committed = committed + @a WHERE record_id = @r", EffectShape.AdditiveDelta)]
    [InlineData("UPDATE stock_balance SET qty = qty - @q + @sf WHERE item = @i RETURNING qty", EffectShape.AdditiveDelta)]
    [InlineData("UPDATE budget_line SET committed = @a WHERE record_id = @r", EffectShape.AbsoluteSet)]
    [InlineData("UPDATE budget_line SET committed = committed - committed + @a WHERE record_id = @r", EffectShape.AbsoluteSet)]
    [InlineData("UPDATE budget_line SET committed = committed + @a, limit_amount = @b WHERE record_id = @r", EffectShape.AbsoluteSet)]
    [InlineData("INSERT INTO budget_line VALUES (@r, @a) ON CONFLICT (record_id) DO UPDATE SET committed = @a", EffectShape.AbsoluteSet)]
    [InlineData("DELETE FROM commitment WHERE operation_id = @o", EffectShape.AbsoluteSet)]
    [InlineData("UPDATE record_owner SET version = version + 1, body = @b WHERE record_id = @r", EffectShape.OwnedDocumentEdit)]
    public void The_writer_derives_the_shape_from_the_sql(string sql, EffectShape expected)
    {
        Assert.Equal(expected, EffectWriter.Classify(sql));
    }

    /// <summary>
    /// One statement per call. A second statement after ';' (or hidden behind a comment) would run with the first statement's shape,
    /// so the classifier and the read path refuse it before anything runs. A single trailing ';' is allowed.
    /// </summary>
    [Theory]
    [InlineData("INSERT INTO payment VALUES (@o); DELETE FROM commitment WHERE operation_id = @o")]
    [InlineData("INSERT INTO payment VALUES (@o);UPDATE budget_line SET committed = @a WHERE record_id = @r")]
    [InlineData("UPDATE budget_line SET committed = committed + @a WHERE record_id = @r; DELETE FROM payment")]
    [InlineData("UPDATE budget_line SET committed = committed + @a WHERE record_id = @r -- ; DELETE FROM payment")]
    [InlineData("INSERT INTO payment VALUES (@o) /* ; */")]
    [InlineData("INSERT INTO payment VALUES (@o);;")]
    public void A_second_statement_or_a_comment_is_refused_by_the_classifier(string sql)
    {
        var thrown = Assert.Throws<InvalidOperationException>(() => EffectWriter.Classify(sql));
        Assert.Contains("one statement", thrown.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("SELECT 1; DELETE FROM payment")]
    [InlineData("SELECT committed FROM budget_line WHERE record_id = @r FOR UPDATE; UPDATE budget_line SET committed = 0")]
    [InlineData("SELECT 1 -- ; DELETE FROM payment")]
    public async Task A_read_with_a_second_statement_or_a_comment_is_refused_before_it_runs(string sql)
    {
        var ran = new List<string>();
        var writer = new EffectWriter("payment.fake", new HashSet<EffectShape> { EffectShape.AppendFact }, (s, _) => { ran.Add(s); return Task.FromResult(1); },
            (s, _) => { ran.Add(s); return Task.FromResult<object?>(null); });

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => writer.ReadAsync(sql));

        Assert.Contains("one statement", thrown.Message, StringComparison.Ordinal);
        Assert.Empty(ran);
    }

    [Theory]
    [InlineData("INSERT INTO payment VALUES (@o);", EffectShape.AppendFact)]
    [InlineData("UPDATE budget_line SET committed = committed + @a WHERE record_id = @r ;", EffectShape.AdditiveDelta)]
    public void A_single_trailing_semicolon_is_still_one_statement(string sql, EffectShape expected)
    {
        Assert.Equal(expected, EffectWriter.Classify(sql));
    }

    [Fact]
    public async Task A_write_of_a_shape_the_effect_did_not_declare_is_refused_before_it_runs()
    {
        var ran = new List<string>();
        var writer = new EffectWriter("payment.fake", new HashSet<EffectShape> { EffectShape.AppendFact }, (sql, _) => { ran.Add(sql); return Task.FromResult(1); },
            (sql, _) => { ran.Add(sql); return Task.FromResult<object?>(null); });

        await writer.WriteAsync("INSERT INTO payment VALUES (@o)", ("o", Guid.Empty));
        var delta = await Assert.ThrowsAsync<InvalidOperationException>(() => writer.WriteAsync("UPDATE budget_line SET committed = committed + @a WHERE record_id = @r"));
        var set = await Assert.ThrowsAsync<InvalidOperationException>(() => writer.WriteAsync("UPDATE budget_line SET committed = @a WHERE record_id = @r"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => writer.ReadAsync("DELETE FROM payment"));

        Assert.Equal("INSERT INTO payment VALUES (@o)", Assert.Single(ran));
        Assert.Contains("wrote a AdditiveDelta it does not declare", delta.Message, StringComparison.Ordinal);
        Assert.Contains("wrote a AbsoluteSet it does not declare", set.Message, StringComparison.Ordinal);
        Assert.Equal(new[] { EffectShape.AppendFact }, writer.Used.Order());
    }

    /// <summary>Runs every registered effect on a recording writer: the shapes it actually writes equal the shapes it declares, no more and no fewer.</summary>
    [Fact]
    public async Task Every_effect_writes_exactly_the_shapes_it_declares()
    {
        foreach (var (kind, effect) in SyncSpikeEffects.All)
        {
            var used = new HashSet<EffectShape>();
            foreach (var compensating in new[] { false, true })
            {
                var writer = new EffectWriter(kind, effect.Shapes, (_, _) => Task.FromResult(1), (sql, _) => Task.FromResult<object?>(sql.Contains("exception_item", StringComparison.Ordinal) ? (object)1L : 5m));
                using var json = JsonDocument.Parse(SamplePayload(kind));
                var op = new SyncOperation(Guid.CreateVersion7(), "site-a", 1, kind, Guid.CreateVersion7(), SamplePayload(kind), [Guid.CreateVersion7()], "none", "accept", 3, DateTimeOffset.UnixEpoch);
                await effect.Apply(new EffectContext(op, json.RootElement, compensating, DateTimeOffset.UnixEpoch, writer));
                used.UnionWith(writer.Used);
            }

            Assert.True(used.SetEquals(effect.Shapes), $"{kind}: declares {string.Join(",", effect.Shapes.Order())} but writes {string.Join(",", used.Order())}");
        }
    }

    [Fact]
    public void The_fingerprint_is_over_length_prefixed_fields_so_moving_a_separator_changes_it()
    {
        var id = Guid.CreateVersion7();
        var record = Guid.CreateVersion7();
        var a = new SyncOperation(id, "site|a", 1, "time.entry", record, "{}", [], "none", "accept", 3, DateTimeOffset.UnixEpoch);
        var b = a with { SiteId = "site", Kind = "a|time.entry" };
        var c = a with { DependsOn = [record] };
        var d = a with { CreatedAt = DateTimeOffset.UnixEpoch.AddDays(1) };

        // a and b join to the same "site|a|time.entry" with a '|' separator; the length-prefixed fingerprint still tells them apart
        Assert.Equal(string.Join('|', a.SiteId, a.Kind), string.Join('|', b.SiteId, b.Kind));
        Assert.NotEqual(a.Fingerprint(), b.Fingerprint());
        Assert.NotEqual(a.Fingerprint(), c.Fingerprint());
        Assert.Equal(a.Fingerprint(), d.Fingerprint()); // created_at is display only
        Assert.Equal(64, a.Fingerprint().Length);
    }

    private static string SamplePayload(string kind) => kind switch
    {
        "time.entry" => """{"hours": 1}""",
        "transfer.dispatch" or "transfer.receive" or "stock.issue" => """{"item": "pipe", "qty": 1}""",
        "bank.payment" => """{"period": "2026-11", "amount": 1}""",
        "commitment.add" or "approval.apply" => """{"amount": 1}""",
        "doc.edit" => """{"body": "b"}""",
        _ => throw new InvalidOperationException($"no sample payload for '{kind}'"),
    };
}
