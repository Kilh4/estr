using Estr.Kernel;
using Estr.Platform.Lists.Domain;

namespace Estr.UnitTests;

/// <summary>Slice 12: the rules of choice lists without a database (docs/business-rules/lists.md).</summary>
public sealed class ChoiceRulesTests
{
    private static readonly DateOnly Today = new(2026, 11, 17);

    private static readonly ChoiceList Reasons = new("contracts.cancellation_reason", "سبب الإلغاء", "", ListLevel.Extensible, "contracts", true, true, 200);

    private static readonly ChoiceList Fuel = new("fleet.fuel_policy", "سياسة الوقود", "", ListLevel.System, "fleet", true, false, 200);

    private static readonly ChoiceList Mine = new("x_vendors", "فئات الموردين", "", ListLevel.User, "tenant", false, false, 200);

    private static ChoiceItem Product(string code, string name) => new(Reasons.Code, code, name, "", 10, true, null, new DateOnly(2000, 1, 1), null);

    private static readonly ChoiceItem[] ReasonItems = [Product("funding", "تعثر تمويل"), Product("dispute", "خلاف")];

    [Fact]
    public void What_the_user_types_lands_in_the_tenant_namespace_and_never_takes_a_product_code()
    {
        Assert.Equal("x_funding", ChoiceRules.TenantCode("funding", _ => false, "العنصر", 40));
        Assert.Equal("x_funding", ChoiceRules.TenantCode(" X_Funding ", _ => false, "العنصر", 40));
        Assert.Equal("x_3", ChoiceRules.TenantCode(null, c => c is "x_1" or "x_2", "العنصر", 40));
        Assert.Equal("lists.code_taken", Assert.Throws<DomainException>(() => ChoiceRules.TenantCode("late", c => c == "x_late", "العنصر", 40)).Code);
        Assert.Equal("lists.code_invalid", Assert.Throws<DomainException>(() => ChoiceRules.TenantCode("1st", _ => false, "العنصر", 40)).Code);
        Assert.Equal("lists.code_invalid", Assert.Throws<DomainException>(() => ChoiceRules.TenantCode("تمويل", _ => false, "العنصر", 40)).Code);
        Assert.Equal("lists.code_invalid", Assert.Throws<DomainException>(() => ChoiceRules.TenantCode(new string('a', 39), _ => false, "العنصر", 40)).Code);
    }

    [Fact]
    public void A_system_list_takes_no_items_and_a_full_list_takes_no_more()
    {
        Assert.Equal("lists.system_list", Assert.Throws<DomainException>(() => ChoiceRules.EnsureCanAdd(Fuel, 3)).Code);
        Assert.Equal("lists.list_full", Assert.Throws<DomainException>(() => ChoiceRules.EnsureCanAdd(Reasons with { MaxItems = 2 }, 2)).Code);
        ChoiceRules.EnsureCanAdd(Reasons, 5);
        ChoiceRules.EnsureCanAdd(Mine, 0);
    }

    [Fact]
    public void Product_items_never_change_through_the_application()
    {
        Assert.Equal("lists.product_item_fixed", Assert.Throws<DomainException>(() => ChoiceRules.EnsureCanChange(ReasonItems[0])).Code);
        ChoiceRules.EnsureCanChange(ReasonItems[0] with { Code = "x_late", IsProduct = false });
    }

    [Fact]
    public void Where_the_program_acts_on_items_a_tenant_item_names_the_product_item_it_behaves_like()
    {
        var missing = Assert.Throws<DomainException>(() => ChoiceRules.BehavesLike(Reasons, null, ReasonItems, Today));
        Assert.Equal("lists.behavior_required", missing.Code);
        Assert.Contains("تعثر تمويل (funding)", missing.Message, StringComparison.Ordinal);
        Assert.Equal("funding", ChoiceRules.BehavesLike(Reasons, "funding", ReasonItems, Today));
        Assert.Equal("lists.behavior_unknown", Assert.Throws<DomainException>(() => ChoiceRules.BehavesLike(Reasons, "x_other", ReasonItems, Today)).Code);
        var ended = new[] { ReasonItems[0] with { ValidTo = Today } };
        Assert.Equal("lists.behavior_unknown", Assert.Throws<DomainException>(() => ChoiceRules.BehavesLike(Reasons, "funding", ended, Today)).Code);
        Assert.Equal("lists.behavior_not_applicable", Assert.Throws<DomainException>(() => ChoiceRules.BehavesLike(Mine, "funding", ReasonItems, Today)).Code);
        Assert.Null(ChoiceRules.BehavesLike(Reasons with { BehaviorRequired = false }, " ", ReasonItems, Today));
    }

    [Fact]
    public void Validity_is_never_given_to_or_taken_from_the_past()
    {
        Assert.Equal(Today, ChoiceRules.ValidFrom(null, Today));
        Assert.Equal(Today.AddDays(5), ChoiceRules.ValidFrom(Today.AddDays(5), Today));
        Assert.Equal("lists.start_in_past", Assert.Throws<DomainException>(() => ChoiceRules.ValidFrom(Today.AddDays(-1), Today)).Code);

        Assert.Null(ChoiceRules.ValidTo(null, Today, Today));
        Assert.Equal(Today.AddDays(1), ChoiceRules.ValidTo(Today.AddDays(1), Today, Today));
        Assert.Equal("lists.end_in_past", Assert.Throws<DomainException>(() => ChoiceRules.ValidTo(Today.AddDays(-1), new DateOnly(2026, 1, 1), Today)).Code);
        Assert.Equal("lists.end_before_start", Assert.Throws<DomainException>(() => ChoiceRules.ValidTo(Today.AddDays(3), Today.AddDays(3), Today)).Code);
    }

    [Fact]
    public void An_item_that_ended_before_today_is_not_reopened_after_the_fact()
    {
        var from = new DateOnly(2026, 1, 1);
        Assert.Equal("lists.end_passed", Assert.Throws<DomainException>(() => ChoiceRules.NewEnd(Today.AddDays(-3), null, from, Today)).Code);
        Assert.Equal("lists.end_passed", Assert.Throws<DomainException>(() => ChoiceRules.NewEnd(Today.AddDays(-3), Today.AddDays(5), from, Today)).Code);
        Assert.Equal(Today.AddDays(-3), ChoiceRules.NewEnd(Today.AddDays(-3), Today.AddDays(-3), from, Today));
        Assert.Null(ChoiceRules.NewEnd(Today, null, from, Today));
        Assert.Equal(Today.AddDays(9), ChoiceRules.NewEnd(Today.AddDays(2), Today.AddDays(9), from, Today));
        Assert.Equal(Today, ChoiceRules.NewEnd(null, Today, from, Today));
    }

    [Fact]
    public void An_item_is_in_force_from_its_start_up_to_but_not_on_its_end()
    {
        var item = ReasonItems[0] with { ValidFrom = Today, ValidTo = Today.AddDays(10) };
        Assert.False(item.InForceOn(Today.AddDays(-1)));
        Assert.True(item.InForceOn(Today));
        Assert.True(item.InForceOn(Today.AddDays(9)));
        Assert.False(item.InForceOn(Today.AddDays(10)));

        var list = Reasons;
        Assert.Equal("lists.item_not_in_force", Assert.Throws<DomainException>(() => ChoiceRules.InForce(list, item, item.Code, Today.AddDays(10))).Code);
        var early = Assert.Throws<DomainException>(() => ChoiceRules.InForce(list, item, item.Code, Today.AddDays(-1)));
        Assert.Contains("يبدأ في 2026-11-17", early.Message, StringComparison.Ordinal);
        Assert.Equal("lists.item_unknown", Assert.Throws<DomainException>(() => ChoiceRules.InForce(list, null, "nope", Today)).Code);
        Assert.Same(item, ChoiceRules.InForce(list, item, item.Code, Today.AddDays(3)));
    }

    [Fact]
    public void Two_items_in_force_together_never_share_a_name_but_an_ended_one_frees_it()
    {
        Assert.Equal("ab c", ChoiceRules.NameKey("  AB   ـc "));
        Assert.Equal("lists.name_taken", Assert.Throws<DomainException>(() => ChoiceRules.EnsureNameFree(ReasonItems, " تعثر   تمويل ", Today, null, null)).Code);

        var ended = new[] { ReasonItems[0] with { ValidTo = Today } };
        ChoiceRules.EnsureNameFree(ended, "تعثر تمويل", Today, null, null);
        Assert.Equal("lists.name_taken", Assert.Throws<DomainException>(() => ChoiceRules.EnsureNameFree(ended, "تعثر تمويل", Today.AddDays(-5), null, null)).Code);
        ChoiceRules.EnsureNameFree(ReasonItems, "تعثر تمويل", Today, null, except: "funding");
    }

    /// <summary>D105 (owner, 2026-12-09): the limit is 100 visible characters (graphemes); a separate storage limit stops abuse.</summary>
    [Fact]
    public void The_name_limit_counts_visible_characters_and_storage_has_its_own_limit()
    {
        var voweled = string.Concat(Enumerable.Repeat("بِ", 100)); // 100 graphemes, 200 UTF-16 units
        Assert.Equal(voweled, ChoiceRules.Name(voweled, "العنصر"));
        Assert.Equal("lists.name_invalid", Assert.Throws<DomainException>(() => ChoiceRules.Name(voweled + "بِ", "العنصر")).Code);
        var family = string.Concat(Enumerable.Repeat("\U0001F468‍\U0001F469‍\U0001F467", 100)); // 100 graphemes, 800 units
        Assert.Equal("lists.name_too_long_to_store", Assert.Throws<DomainException>(() => ChoiceRules.Name(family, "العنصر")).Code);
    }

    [Fact]
    public void Names_are_trimmed_and_bounded_and_dates_print_gregorian_whatever_the_culture()
    {
        Assert.Equal("قرار العميل", ChoiceRules.Name("  قرار   العميل ", "العنصر"));
        Assert.Equal("lists.name_invalid", Assert.Throws<DomainException>(() => ChoiceRules.Name("   ", "العنصر")).Code);
        Assert.Equal("lists.name_invalid", Assert.Throws<DomainException>(() => ChoiceRules.Name(new string('ب', 101), "العنصر")).Code);
        Assert.Equal(30, ChoiceRules.SortOrder(null, [Product("a", "أ") with { SortOrder = 20 }]));

        var culture = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("ar-SA");
            Assert.Equal("2026-11-17", ChoiceRules.Day(Today));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = culture;
        }
    }

    [Fact]
    public void The_business_date_is_the_day_in_Saudi_Arabia()
    {
        var late = new FixedClock(new DateTimeOffset(2026, 11, 17, 21, 30, 0, TimeSpan.Zero));
        Assert.Equal(new DateOnly(2026, 11, 18), BusinessDate.Today(late));
        var early = new FixedClock(new DateTimeOffset(2026, 11, 17, 20, 59, 0, TimeSpan.Zero));
        Assert.Equal(new DateOnly(2026, 11, 17), BusinessDate.Today(early));
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
