using Estr.Kernel;
using Estr.Platform.Identity.Domain;
using Estr.Platform.Identity.Infrastructure;

namespace Estr.UnitTests;

/// <summary>Pure identity rules, with the policy defaults of ESTR 5.0 (legacy/server/security.cjs).</summary>
public sealed class IdentityRulesTests
{
    private static readonly CommonPasswords Common = CommonPasswordsFile.Load();
    private static readonly SecurityPolicy Defaults = new(12, 0, 3, 5, 15, 1440, 24, 7, 60, 8);
    private static readonly DateTime T0 = new(2026, 11, 17, 6, 0, 0, DateTimeKind.Utc);

    /// <summary>D101 (owner, 2026-12-09): English letters, digits and . _ - only, NFKC, compared without case.</summary>
    [Theory]
    [InlineData("ahmad.k", "ahmad.k")]
    [InlineData("Site_Eng-2", "Site_Eng-2")]
    [InlineData("ａdmin", "admin")] // full-width a folds to a
    [InlineData("  ali  ", "ali")]
    public void A_user_name_is_ascii_after_nfkc(string typed, string stored) => Assert.Equal(stored, UsernameKey.Validate(typed));

    [Theory]
    [InlineData("أحمد")]
    [InlineData("user١")] // Arabic-Indic one
    [InlineData("a@b.com")]
    [InlineData("paаl")] // Cyrillic a
    [InlineData("a")]
    public void A_user_name_outside_the_allowed_letters_is_refused(string typed) =>
        Assert.Equal("identity.username_invalid", Assert.Throws<DomainException>(() => UsernameKey.Validate(typed)).Code);

    [Fact]
    public void Look_alike_user_names_share_one_key()
    {
        Assert.Equal(UsernameKey.Of("admin"), UsernameKey.Of("Ａｄｍｉｎ"));
        Assert.Equal(UsernameKey.Of("admin"), UsernameKey.Of("ADMIN"));
    }

    [Fact]
    public void Lock_minutes_double_per_lock_and_stop_at_a_day()
    {
        var state = ThrottleState.Clear;
        var at = T0;
        var minutes = new List<int>();
        for (var round = 0; round < 9; round++)
        {
            int? locked = null;
            for (var i = 0; i < 5; i++)
            {
                (state, locked) = LockoutRule.AfterFailure(state, Defaults, at);
                at = at.AddSeconds(1);
            }

            minutes.Add(locked!.Value);
            at = state.LockedUntil!.Value.AddMinutes(1);
        }

        Assert.Equal([15, 30, 60, 120, 240, 480, 960, 1440, 1440], minutes);
    }

    [Fact]
    public void Failures_older_than_a_day_start_over_and_the_doubling_is_forgotten_after_a_week()
    {
        var (s, _) = LockoutRule.AfterFailure(ThrottleState.Clear, Defaults, T0);
        (s, _) = LockoutRule.AfterFailure(s, Defaults, T0.AddMinutes(1));
        Assert.Equal(2, s.Failed);
        (s, _) = LockoutRule.AfterFailure(s, Defaults, T0.AddHours(25));
        Assert.Equal(1, s.Failed);

        var locked = new ThrottleState(4, 3, null, T0);
        var (afterWeek, minutes) = LockoutRule.AfterFailure(locked with { Failed = 0 }, Defaults with { LockAfter = 3 }, T0.AddDays(8));
        Assert.Equal(1, afterWeek.Failed);
        Assert.Null(minutes);
        Assert.Equal(0, afterWeek.Locks);
    }

    [Fact]
    public void Minutes_left_round_up()
    {
        var s = new ThrottleState(0, 1, T0.AddMinutes(14).AddSeconds(1), T0);
        Assert.Equal(15, s.MinutesLeft(T0));
        Assert.True(s.IsLocked(T0));
        Assert.False(s.IsLocked(T0.AddMinutes(15)));
    }

    [Theory]
    [InlineData("password123456", "acc1", "identity.password_common")]
    [InlineData("khalid.s2026!!", "khalid.s", "identity.password_username")]
    [InlineData("aaaaaaaaaaaaaa", "acc2", "identity.password_common")]
    [InlineData("123456789012345", "acc2", "identity.password_common")]
    [InlineData("abcdefghijklmn", "acc2", "identity.password_common")]
    [InlineData("short-pass1", "acc2", "identity.password_length")]
    [InlineData("               ", "acc2", "identity.password_length")]
    public void Password_rules_refuse(string password, string username, string code)
    {
        var ex = Assert.Throws<DomainException>(() => PasswordRules.Validate(password, username, Defaults, Common));
        Assert.Equal(code, ex.Code);
    }

    [Fact]
    public void Classes_apply_when_the_policy_asks_for_them()
    {
        var strict = Defaults with { Classes = 3 };
        Assert.Equal("identity.password_classes", Assert.Throws<DomainException>(() => PasswordRules.Validate("all-lowercase-words", "acc3", strict, Common)).Code);
        PasswordRules.Validate("Strong-Pass-2026", "acc4", strict, Common);
        PasswordRules.Validate("كلمة-مرور-عربية-2026", "acc5", strict, Common); // Arabic letters count as the letter class
    }

    [Fact]
    public void Sessions_expire_on_idle_or_absolute_limit()
    {
        Assert.Null(SessionRules.ExpiryReason(T0, T0, T0.AddMinutes(60), Defaults));
        Assert.Equal("idle", SessionRules.ExpiryReason(T0, T0, T0.AddMinutes(61), Defaults));
        Assert.Equal("absolute", SessionRules.ExpiryReason(T0, T0.AddHours(8), T0.AddHours(8).AddMinutes(1), Defaults));
    }

    [Fact]
    public void Production_hashing_cost_is_owasp_minimum()
    {
        Assert.Equal(600_000, Pbkdf2PasswordHasher.ProductionIterations);
    }

    [Fact]
    public void Hashes_verify_salt_differs_and_weaker_hashes_need_rehash()
    {
        var weak = new Pbkdf2PasswordHasher(10_000);
        var a = weak.Hash("Strong-Pass-2026");
        var b = weak.Hash("Strong-Pass-2026");
        Assert.NotEqual(a, b);
        Assert.True(weak.Verify("Strong-Pass-2026", a));
        Assert.False(weak.Verify("strong-pass-2026", a));
        Assert.False(weak.Verify("Strong-Pass-2026", a[..^4] + "AAA="));
        Assert.False(weak.Verify("x", "salt:not-our-format"));
        Assert.False(weak.NeedsRehash(a));
        Assert.True(new Pbkdf2PasswordHasher(20_000).NeedsRehash(a));
    }
}
