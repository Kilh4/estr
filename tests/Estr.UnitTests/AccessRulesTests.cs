using Estr.Kernel;
using Estr.Platform.Access.Domain;

namespace Estr.UnitTests;

/// <summary>The pure rules of granting (docs/business-rules/access.md).</summary>
public sealed class AccessRulesTests
{
    private static readonly DateTime Now = new(2026, 11, 17, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void No_escalation_names_exactly_what_the_grantor_lacks()
    {
        var held = new HashSet<string>(StringComparer.Ordinal) { "access.grants.manage", "access.grants.view" };
        Assert.Empty(AccessRules.NotHeld(["access.grants.view"], held));
        Assert.Equal(["organization.legal_entity.manage", "organization.structure.manage"],
            AccessRules.NotHeld(["organization.structure.manage", "access.grants.view", "organization.legal_entity.manage"], held));
    }

    [Fact]
    public void A_temporary_role_ends_in_the_future()
    {
        Assert.Null(AccessRules.ValidTo(null, Now));
        Assert.Equal(Now.AddDays(3), AccessRules.ValidTo(Now.AddDays(3), Now));
        Assert.Equal("access.valid_to_past", Assert.Throws<DomainException>(() => AccessRules.ValidTo(Now, Now)).Code);
        Assert.Equal("access.valid_to_past", Assert.Throws<DomainException>(() => AccessRules.ValidTo(Now.AddSeconds(-1), Now)).Code);
    }

    [Fact]
    public void An_assignment_is_live_between_its_start_and_its_end_unless_revoked()
    {
        var a = new Assignment(Guid.NewGuid(), Guid.NewGuid(), "access_manager", Guid.NewGuid(), Now, Now.AddHours(4), Now, "user:x", null, null);
        Assert.False(a.IsLive(Now.AddSeconds(-1)));
        Assert.True(a.IsLive(Now));
        Assert.True(a.IsLive(Now.AddHours(4).AddTicks(-1)));
        Assert.False(a.IsLive(Now.AddHours(4)));
        Assert.False((a with { RevokedAt = Now.AddHours(1), RevokedBy = "user:y" }).IsLive(Now.AddMinutes(1)));
    }

    [Theory]
    [InlineData(" Site_Storekeeper ", "site_storekeeper")]
    [InlineData("qs2", "qs2")]
    public void Role_codes_are_trimmed_and_lower_cased(string input, string expected) => Assert.Equal(expected, AccessRules.RoleCode(input));

    [Theory]
    [InlineData("")]
    [InlineData("a")]
    [InlineData("2qs")]
    [InlineData("site-storekeeper")]
    [InlineData("أمين_مستودع")]
    public void Bad_role_codes_are_refused(string input) =>
        Assert.Equal("access.role_code_invalid", Assert.Throws<DomainException>(() => AccessRules.RoleCode(input)).Code);
}
