using Estr.Kernel;
using Estr.Platform.Lists.Domain;

namespace Estr.UnitTests;

public sealed class AuditListsFindings
{
    [Fact]
    public void An_open_ended_item_reserves_its_name_on_the_last_supported_date()
    {
        var today = new DateOnly(2026, 12, 8);
        var lastDay = ChoiceRules.ValidFrom(DateOnly.MaxValue, today);
        var existing = new ChoiceItem("x_categories", "x_existing", "فئة", "", 10, false, null, today, null);

        Assert.True(existing.InForceOn(lastDay));
        var refusal = Assert.Throws<DomainException>(() =>
            ChoiceRules.EnsureNameFree([existing], existing.Name, lastDay, null, except: null));
        Assert.Equal("lists.name_taken", refusal.Code);
    }
}
