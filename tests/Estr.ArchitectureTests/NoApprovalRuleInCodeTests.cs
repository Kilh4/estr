using System.Text.RegularExpressions;

namespace Estr.ArchitectureTests;

/// <summary>
/// FF-07 (constitution 17): approval rules are dated data managed by the company, not conditions in code. Who approves and
/// from which amount lives in approval_route_steps; code that compares an amount to a fixed number, or decides by a role's
/// name, is a ladder hidden from the people who own it.
/// </summary>
public sealed partial class NoApprovalRuleInCodeTests
{
    [Fact]
    public void FF07_no_amount_threshold_or_role_name_decides_approval_in_code()
    {
        var src = Path.Combine(EstrAssemblies.RepoRoot, "src");
        var offenders = new List<string>();
        foreach (var file in Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
                     .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                                 && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)))
        {
            var text = CsComment().Replace(File.ReadAllText(file), string.Empty);
            foreach (Match m in AmountThreshold().Matches(text))
            {
                offenders.Add($"{Path.GetRelativePath(src, file)}: {m.Value}");
            }

            foreach (Match m in RoleDecides().Matches(text))
            {
                offenders.Add($"{Path.GetRelativePath(src, file)}: {m.Value}");
            }
        }

        Assert.Empty(offenders);
    }

    [Fact]
    public void FF07_the_checks_catch_what_they_are_for()
    {
        Assert.Matches(AmountThreshold(), "if (request.Amount >= 50000m)");
        Assert.Matches(AmountThreshold(), "amount < 1_000");
        Assert.Matches(RoleDecides(), "if (step.RoleCode == \"finance_manager\")");
        Assert.DoesNotMatch(AmountThreshold(), "amount >= MinAmount");
        Assert.DoesNotMatch(AmountThreshold(), "amount < 0m");
    }

    // An amount compared with a positive number literal (zero is a sign check, not a ladder).
    [GeneratedRegex(@"(?i)\b\w*amount\w*\s*(>=|<=|>|<)\s*[1-9][0-9_]*(\.[0-9]+)?m?\b", RegexOptions.CultureInvariant)]
    private static partial Regex AmountThreshold();

    // A step's role compared with a fixed role code.
    [GeneratedRegex(@"\bRoleCode\s*(==|!=)\s*""[a-z_]+""", RegexOptions.CultureInvariant)]
    private static partial Regex RoleDecides();

    [GeneratedRegex(@"//[^\n]*|/\*.*?\*/", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex CsComment();
}
