using Estr.Kernel;
using Estr.Platform.Workflow.Domain;

namespace Estr.UnitTests;

/// <summary>Slice 13: the approval rules without a database (docs/business-rules/workflow.md).</summary>
public sealed class ApprovalRulesTests
{
    private static readonly RouteStep Manager = new(1, "مدير المشروع", "approver", Sar(0m), null);

    private static readonly RouteStep Director = new(2, "المدير المالي", "approver", Sar(50_000m), null);

    private static readonly RouteStep Small = new(3, "اعتماد صغير", "approver", Sar(0m), Sar(999.99m));

    private static Money Sar(decimal amount) => Money.Of(amount, Currency.Sar);

    [Fact]
    public void Amounts_are_riyal_text_with_at_most_two_decimals()
    {
        Assert.Equal(Sar(1500.5m), ApprovalRules.Amount(" 1500.5 ", "المبلغ"));
        Assert.Equal("1500.50", ApprovalRules.AmountText(Sar(1500.5m)));
        foreach (var bad in new[] { "-1", "1,500", "1500.555", "١٥٠٠", "1e3", "", null })
        {
            Assert.Equal("workflow.amount_invalid", Assert.Throws<DomainException>(() => ApprovalRules.Amount(bad, "المبلغ")).Code);
        }
    }

    [Fact]
    public void Fifteen_integer_digits_is_the_largest_amount_and_sixteen_is_refused_not_stored()
    {
        Assert.Equal(Sar(999_999_999_999_999.99m), ApprovalRules.Amount("999999999999999.99", "المبلغ"));
        Assert.Equal("999999999999999.99", ApprovalRules.AmountText(Sar(999_999_999_999_999.99m)));
        Assert.Equal("workflow.amount_invalid", Assert.Throws<DomainException>(() => ApprovalRules.Amount("1000000000000000", "المبلغ")).Code);
        Assert.Equal("workflow.amount_invalid", Assert.Throws<DomainException>(() => ApprovalRules.Amount("9999999999999999.99", "المبلغ")).Code);
        Assert.Equal("workflow.amount_invalid", Assert.Throws<DomainException>(() => ApprovalRules.PartialAmount("1000000000000000", Sar(8_000m))).Code);
    }

    [Fact]
    public void A_step_limit_of_sixteen_digits_is_refused_and_fifteen_is_accepted()
    {
        var ok = ApprovalRules.Steps([new StepInput("س", "approver", "0", "999999999999999.99")]);
        Assert.Equal(Sar(999_999_999_999_999.99m), ok[0].MaxAmount);
        Assert.Equal("workflow.amount_invalid", Assert.Throws<DomainException>(() => ApprovalRules.Steps([new StepInput("س", "approver", "0", "1000000000000000")])).Code);
        Assert.Equal("workflow.amount_invalid", Assert.Throws<DomainException>(() => ApprovalRules.Steps([new StepInput("س", "approver", "1000000000000000", null)])).Code);
    }

    [Fact]
    public void A_step_limit_is_inclusive_on_both_sides_down_to_one_halala_and_a_fixed_amount_range_applies_to_that_amount_only()
    {
        Assert.True(Small.AppliesTo(Sar(0m)));
        Assert.True(Small.AppliesTo(Sar(999.99m)));
        Assert.False(Small.AppliesTo(Sar(1_000m)));
        Assert.False(Small.AppliesTo(Sar(999.9901m)));
        var exact = new RouteStep(1, "ثابت", "approver", Sar(500m), Sar(500.00m));
        Assert.False(exact.AppliesTo(Sar(499.99m)));
        Assert.True(exact.AppliesTo(Sar(500m)));
        Assert.False(exact.AppliesTo(Sar(500.01m)));
        Assert.True(Manager.AppliesTo(Sar(999_999_999_999_999.9999m)));
        Assert.True(Manager.AppliesTo(Money.Zero(Currency.Sar)));
    }

    [Fact]
    public void The_wire_takes_two_decimals_so_a_third_to_a_fifth_decimal_is_refused_before_Money_sees_it()
    {
        foreach (var bad in new[] { "1.234", "1.2345", "1.23456", "0.00001" })
        {
            Assert.Equal("workflow.amount_invalid", Assert.Throws<DomainException>(() => ApprovalRules.Amount(bad, "المبلغ")).Code);
        }

        Assert.Equal("money.precision", Assert.Throws<DomainException>(() => Money.Parse("1.23456", Currency.Sar)).Code);
        Assert.Equal("money.not_rounded", Assert.Throws<DomainException>(() => ApprovalRules.AmountText(Money.Of(1.2345m, Currency.Sar))).Code);
    }

    [Fact]
    public void A_route_has_one_to_ten_named_steps_with_a_role_and_a_sane_range()
    {
        var steps = ApprovalRules.Steps([new StepInput(" مدير ", "approver", null, null), new StepInput("مالي", "approver", "50000", "")]);
        Assert.Equal([new RouteStep(1, "مدير", "approver", Sar(0m), null), new RouteStep(2, "مالي", "approver", Sar(50_000m), null)], steps);
        Assert.Equal("workflow.steps_count", Assert.Throws<DomainException>(() => ApprovalRules.Steps([])).Code);
        Assert.Equal("workflow.steps_count", Assert.Throws<DomainException>(() => ApprovalRules.Steps(Enumerable.Repeat(new StepInput("س", "approver", null, null), 11).ToList())).Code);
        Assert.Equal("workflow.step_name", Assert.Throws<DomainException>(() => ApprovalRules.Steps([new StepInput(" ", "approver", null, null)])).Code);
        Assert.Equal("workflow.step_role", Assert.Throws<DomainException>(() => ApprovalRules.Steps([new StepInput("س", null, null, null)])).Code);
        Assert.Equal("workflow.step_range", Assert.Throws<DomainException>(() => ApprovalRules.Steps([new StepInput("س", "approver", "100", "99.99")])).Code);
    }

    [Fact]
    public void The_plan_skips_steps_outside_the_amount_and_waits_on_the_first_that_applies()
    {
        var small = ApprovalRules.Plan([Manager, Director], Sar(49_999.99m), "م");
        Assert.Equal([StepStatus.Pending, StepStatus.Skipped], small.Select(p => p.Status));
        var large = ApprovalRules.Plan([Manager, Director], Sar(50_000m), "م");
        Assert.Equal([StepStatus.Pending, StepStatus.Waiting], large.Select(p => p.Status));
        var onlyBig = ApprovalRules.Plan([Small with { No = 1 }, Director], Sar(60_000m), "م");
        Assert.Equal([StepStatus.Skipped, StepStatus.Pending], onlyBig.Select(p => p.Status));
        Assert.Equal(2, ApprovalRules.Next(large, 1)!.Step.No);
        Assert.Null(ApprovalRules.Next(small, 1));
    }

    private static readonly RouteStep Tier1 = new(1, "الأول", "approver", Sar(0m), Sar(5_000m));

    private static readonly RouteStep Tier2 = new(2, "الثاني", "approver", Sar(5_000m), null);

    [Fact]
    public void An_amountless_request_passes_every_step_of_the_route_while_one_with_an_amount_still_skips_by_range()
    {
        // BR-WF17 (owner decision W2): no amount means all steps; BR-WF03 is unchanged for a request that has one.
        Assert.Equal([StepStatus.Pending, StepStatus.Waiting], ApprovalRules.Plan([Tier1, Tier2], Sar(0m), "م").Select(p => p.Status));
        Assert.Equal([StepStatus.Pending, StepStatus.Skipped], ApprovalRules.Plan([Tier1, Tier2], Sar(3_000m), "م").Select(p => p.Status));
        Assert.Equal([StepStatus.Pending, StepStatus.Waiting], ApprovalRules.Plan([Tier1, Tier2], Sar(5_000m), "م").Select(p => p.Status));
        Assert.Equal([StepStatus.Skipped, StepStatus.Pending], ApprovalRules.Plan([Tier1, Tier2], Sar(5_000.01m), "م").Select(p => p.Status));
    }

    [Fact]
    public void An_amountless_request_is_planned_even_when_no_step_starts_at_zero_and_a_gap_still_refuses_a_request_with_an_amount()
    {
        var onlyBig = ApprovalRules.Plan([Director], Sar(0m), "م");
        Assert.Equal([StepStatus.Pending], onlyBig.Select(p => p.Status));
        Assert.True(ApprovalRules.StepApplies(Director, Sar(0m)));
        Assert.False(ApprovalRules.StepApplies(Director, Sar(10m)));
        Assert.Equal("workflow.no_applicable_step", Assert.Throws<DomainException>(() => ApprovalRules.Plan([Director], Sar(10m), "م")).Code);
    }

    [Fact]
    public void A_zero_request_is_fully_approved_at_zero_by_every_step_and_never_partially()
    {
        var zero = Sar(0m);
        var plan = ApprovalRules.Plan([Tier1, Tier2], zero, "م");
        Assert.Equal(zero, ApprovalRules.ApprovedSoFar(plan, zero));
        Assert.Equal("approved", ApprovalRules.ApprovedOutcome(zero, zero));
        Assert.Equal("workflow.partial_amount", Assert.Throws<DomainException>(() => ApprovalRules.PartialAmount("0.50", zero)).Code);
    }

    [Fact]
    public void An_amount_no_step_covers_is_refused_never_approved_silently()
    {
        var gap = Assert.Throws<DomainException>(() => ApprovalRules.Plan([Small, Director with { No = 4 }], Sar(10_000m), "مسار المشتريات"));
        Assert.Equal("workflow.no_applicable_step", gap.Code);
        Assert.Contains("10000.00", gap.Message, StringComparison.Ordinal);
        Assert.Contains("مسار المشتريات", gap.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Nobody_decides_their_own_request_or_approves_two_steps_of_it()
    {
        var requester = Guid.NewGuid();
        var first = Guid.NewGuid();
        var plan = new[]
        {
            new PlannedStep(Manager, StepStatus.Approved, first, DateTime.UnixEpoch, string.Empty),
            new PlannedStep(Director, StepStatus.Pending, null, null, string.Empty),
        };
        Assert.Equal("workflow.self_approval", Assert.Throws<DomainException>(() => ApprovalRules.EnsureSeparateDuties(requester, requester, plan)).Code);
        Assert.Equal("workflow.second_step", Assert.Throws<DomainException>(() => ApprovalRules.EnsureSeparateDuties(first, requester, plan)).Code);
        ApprovalRules.EnsureSeparateDuties(Guid.NewGuid(), requester, plan);
    }

    [Fact]
    public void A_rejection_needs_a_reason_and_an_approval_does_not()
    {
        Assert.Equal("workflow.reason_required", Assert.Throws<DomainException>(() => ApprovalRules.Comment("  ", required: true)).Code);
        Assert.Equal(string.Empty, ApprovalRules.Comment(null, required: false));
        Assert.Equal("workflow.comment_too_long", Assert.Throws<DomainException>(() => ApprovalRules.Comment(new string('ن', 1001), required: false)).Code);
    }

    [Fact]
    public void A_new_version_starts_now_or_later_and_after_the_one_before()
    {
        var now = new DateTimeOffset(2026, 11, 18, 8, 0, 0, TimeSpan.Zero);
        Assert.Equal(now, ApprovalRules.EffectiveFrom(null, now, null));
        Assert.Equal(now.AddDays(2), ApprovalRules.EffectiveFrom(now.AddDays(2), now, null));
        Assert.Equal("workflow.effective_in_past", Assert.Throws<DomainException>(() => ApprovalRules.EffectiveFrom(now.AddHours(-1), now, null)).Code);
        Assert.Equal("workflow.effective_order", Assert.Throws<DomainException>(() => ApprovalRules.EffectiveFrom(now.AddDays(1), now, now.AddDays(3))).Code);
    }

    [Fact]
    public void An_effective_time_sent_with_an_offset_is_the_same_instant_kept_as_utc()
    {
        var now = new DateTimeOffset(2026, 11, 18, 8, 0, 0, TimeSpan.Zero);
        var sent = new DateTimeOffset(2026, 11, 20, 11, 30, 0, TimeSpan.FromHours(3));
        var from = ApprovalRules.EffectiveFrom(sent, now, null);
        Assert.Equal(sent, from);
        Assert.Equal(TimeSpan.Zero, from.Offset);
        Assert.Equal(new DateTimeOffset(2026, 11, 20, 8, 30, 0, TimeSpan.Zero), from);
        // The minute of grace before now is judged on instants, not on the offset the client happened to use.
        Assert.Equal("workflow.effective_in_past", Assert.Throws<DomainException>(() => ApprovalRules.EffectiveFrom(new DateTimeOffset(2026, 11, 18, 10, 58, 0, TimeSpan.FromHours(3)), now, null)).Code);
        Assert.Equal(now, ApprovalRules.EffectiveFrom(new DateTimeOffset(2026, 11, 18, 10, 59, 30, TimeSpan.FromHours(3)), now, null));
    }

    [Fact]
    public void An_effective_time_is_kept_to_the_microsecond_postgresql_stores_as_clock_now_is()
    {
        var now = new DateTimeOffset(2026, 11, 18, 8, 0, 0, TimeSpan.Zero);
        var sent = new DateTimeOffset(2026, 11, 20, 11, 30, 0, TimeSpan.FromHours(3)).AddTicks(1_234_567);
        var from = ApprovalRules.EffectiveFrom(sent, now, null);
        Assert.Equal(0L, from.UtcTicks % 10);
        Assert.Equal(sent.UtcTicks - 7, from.UtcTicks);
        Assert.Equal(TimeSpan.Zero, from.Offset);

        // The order test judges the stored instant: less than a microsecond after the version before is the same instant.
        var previous = ApprovalRules.Microseconds(now.AddDays(3));
        Assert.Equal("workflow.effective_order", Assert.Throws<DomainException>(() => ApprovalRules.EffectiveFrom(previous.AddTicks(9), now, previous)).Code);
        Assert.Equal(previous.AddTicks(10), ApprovalRules.EffectiveFrom(previous.AddTicks(19), now, previous));
    }

    [Fact]
    public void The_inbox_cursor_round_trips_exactly_and_a_foreign_token_is_refused()
    {
        var at = ApprovalRules.Microseconds(new DateTimeOffset(2026, 11, 25, 9, 15, 30, TimeSpan.Zero).AddTicks(1_234_560));
        var cursor = new Estr.Platform.Workflow.Application.InboxCursor(at, Guid.NewGuid());
        var token = cursor.ToToken();
        Assert.Matches("^[A-Za-z0-9_-]+$", token);
        Assert.Equal(cursor, Estr.Platform.Workflow.Application.InboxCursor.Parse(token));
        Assert.Null(Estr.Platform.Workflow.Application.InboxCursor.Parse(null));
        Assert.Null(Estr.Platform.Workflow.Application.InboxCursor.Parse(string.Empty));
        foreach (var bad in new[] { "x", "!!!", token + "A", Convert.ToBase64String("v2:1:00000000000000000000000000000000"u8.ToArray()), new string('A', 200),
                                    Convert.ToBase64String("v1:-5:00000000000000000000000000000000"u8.ToArray()).TrimEnd('=') })
        {
            Assert.Equal("workflow.cursor_invalid", Assert.Throws<DomainException>(() => Estr.Platform.Workflow.Application.InboxCursor.Parse(bad)).Code);
        }
    }

    [Fact]
    public void A_revision_reads_as_a_list_of_changes()
    {
        var after = new[] { Manager with { Name = "مدير الموقع" }, Director with { MinAmount = Sar(25_000m) }, Small with { RoleCode = "auditor" } };
        var changes = ApprovalRules.Diff([Manager, Director], after);
        Assert.Equal(
            [
                "الخطوة 1: الاسم من «مدير المشروع» إلى «مدير الموقع».",
                "الخطوة 2: المبالغ من (من 50000.00 ريال فأكثر) إلى (من 25000.00 ريال فأكثر).",
                "أضيفت الخطوة 3 «اعتماد صغير» للدور auditor (من 0.00 إلى 999.99 ريال).",
            ],
            changes);
        Assert.Equal(["حُذفت الخطوة 2 «المدير المالي»."], ApprovalRules.Diff([Manager, Director], [Manager]));
        Assert.Equal(["لا فرق في الخطوات."], ApprovalRules.Diff([Manager], [Manager]));
    }

    [Fact]
    public void A_partial_approval_only_lowers_what_stands_and_the_outcome_says_whether_anything_was_cut()
    {
        var plan = new[]
        {
            new PlannedStep(Manager, StepStatus.Approved, Guid.NewGuid(), DateTime.UnixEpoch, "خُفّض", Sar(8_000m)),
            new PlannedStep(Director, StepStatus.Pending, null, null, string.Empty),
        };
        Assert.Equal(Sar(8_000m), ApprovalRules.ApprovedSoFar(plan, Sar(10_000m)));
        Assert.Equal(Sar(10_000m), ApprovalRules.ApprovedSoFar([new PlannedStep(Manager, StepStatus.Pending, null, null, string.Empty)], Sar(10_000m)));
        Assert.Equal(Sar(7_500m), ApprovalRules.PartialAmount("7500", Sar(8_000m)));
        foreach (var bad in new[] { "8000", "9000", "0", "0.00" })
        {
            Assert.Equal("workflow.partial_amount", Assert.Throws<DomainException>(() => ApprovalRules.PartialAmount(bad, Sar(8_000m))).Code);
        }

        Assert.Equal("approved", ApprovalRules.ApprovedOutcome(Sar(10_000m), Sar(10_000m)));
        Assert.Equal("partially_approved", ApprovalRules.ApprovedOutcome(Sar(8_000m), Sar(10_000m)));
    }
}
