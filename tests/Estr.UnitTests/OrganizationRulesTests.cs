using Estr.Kernel;
using Estr.Platform.Organization.Application;
using Estr.Platform.Organization.Domain;

namespace Estr.UnitTests;

/// <summary>The structure's pure rules (docs/business-rules/organization.md).</summary>
public sealed class OrganizationRulesTests
{
    [Theory]
    [InlineData(OrgUnitKind.Directorate, OrgUnitKind.HeadOffice)]
    [InlineData(OrgUnitKind.Project, OrgUnitKind.HeadOffice)]
    [InlineData(OrgUnitKind.Project, OrgUnitKind.Directorate)]
    [InlineData(OrgUnitKind.Department, OrgUnitKind.HeadOffice)]
    [InlineData(OrgUnitKind.Department, OrgUnitKind.Directorate)]
    [InlineData(OrgUnitKind.Department, OrgUnitKind.Project)]
    public void Allowed_placements(OrgUnitKind child, OrgUnitKind parent) => OrgRules.EnsureCanSitUnder(child, parent);

    [Theory]
    [InlineData(OrgUnitKind.Directorate, OrgUnitKind.Project, "organization.parent_kind_invalid")]
    [InlineData(OrgUnitKind.Directorate, OrgUnitKind.Directorate, "organization.parent_kind_invalid")]
    [InlineData(OrgUnitKind.Project, OrgUnitKind.Project, "organization.parent_kind_invalid")]
    [InlineData(OrgUnitKind.Project, OrgUnitKind.Department, "organization.parent_kind_invalid")]
    [InlineData(OrgUnitKind.Department, OrgUnitKind.Department, "organization.parent_kind_invalid")]
    [InlineData(OrgUnitKind.HeadOffice, OrgUnitKind.HeadOffice, "organization.second_head_office")]
    public void Refused_placements(OrgUnitKind child, OrgUnitKind parent, string code)
    {
        var ex = Assert.Throws<DomainException>(() => OrgRules.EnsureCanSitUnder(child, parent));
        Assert.Equal(code, ex.Code);
    }

    [Fact]
    public void Kind_rules_make_a_cycle_impossible_even_before_the_subtree_check()
    {
        // A unit can only sit under a kind that ranks above it, so no unit can end up under its own descendant.
        foreach (var child in Enum.GetValues<OrgUnitKind>())
        {
            Assert.All(OrgRules.AllowedParents(child), parent => Assert.True(parent < child, $"{parent} may hold {child}"));
        }
    }

    [Theory]
    [InlineData(" p-101 ", "P-101")]
    [InlineData("HQ", "HQ")]
    [InlineData("dir-east", "DIR-EAST")]
    public void Codes_are_trimmed_and_upper_cased(string input, string expected) => Assert.Equal(expected, OrgRules.Code(input, "الوحدة"));

    [Theory]
    [InlineData("")]
    [InlineData("-P1")]
    [InlineData("P 101")]
    [InlineData("مشروع")]
    [InlineData("P_101")]
    [InlineData("ABCDEFGHIJKLMNOPQRSTUVWXYZ12345")]
    public void Bad_codes_are_refused(string input)
    {
        Assert.Equal("organization.code_invalid", Assert.Throws<DomainException>(() => OrgRules.Code(input, "الوحدة")).Code);
    }

    [Fact]
    public void Only_departments_carry_a_function_and_every_department_has_one()
    {
        Assert.Equal("procurement", OrgRules.Function(OrgUnitKind.Department, " Procurement "));
        Assert.Null(OrgRules.Function(OrgUnitKind.Project, null));
        Assert.Equal("organization.function_required", Assert.Throws<DomainException>(() => OrgRules.Function(OrgUnitKind.Department, " ")).Code);
        Assert.Equal("organization.function_only_for_departments", Assert.Throws<DomainException>(() => OrgRules.Function(OrgUnitKind.Project, "finance")).Code);
    }

    [Theory]
    [InlineData("312345678900003", null)]
    [InlineData("300000000000003", null)]
    [InlineData("312345678900004", "organization.vat_invalid")]
    [InlineData("212345678900003", "organization.vat_invalid")]
    [InlineData("31234567890003", "organization.vat_invalid")]
    [InlineData("٣١٢٣٤٥٦٧٨٩٠٠٠٠٣", "organization.vat_invalid")]
    public void Vat_number_follows_br_ksa_40(string vat, string? error)
    {
        LegalEntity Make() => LegalEntityRules.Create(Guid.NewGuid(), "SHB", "شبيل", null, vat, null, "طريق الملك عبدالعزيز", "1234", "5678", "الفناتير", "الجبيل", "35514");
        if (error is null)
        {
            Assert.Equal(vat, Make().VatNumber);
        }
        else
        {
            Assert.Equal(error, Assert.Throws<DomainException>(Make).Code);
        }
    }

    [Fact]
    public void A_vat_registered_entity_needs_its_whole_national_address()
    {
        var ex = Assert.Throws<DomainException>(() =>
            LegalEntityRules.Create(Guid.NewGuid(), "SHB", "شبيل", null, "312345678900003", null, "طريق", "1234", null, null, "الجبيل", "35514"));
        Assert.Equal("organization.address_incomplete", ex.Code);
        Assert.Contains("الرقم الإضافي", ex.Message, StringComparison.Ordinal);
        Assert.Contains("الحي", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_entity_without_vat_may_have_no_address_but_a_partial_one_is_refused()
    {
        Assert.Null(LegalEntityRules.Create(Guid.NewGuid(), "SUB", "فرعية", null, null, null, null, null, null, null, null, null).Address);
        Assert.Equal("organization.address_incomplete", Assert.Throws<DomainException>(() =>
            LegalEntityRules.Create(Guid.NewGuid(), "SUB", "فرعية", null, null, null, null, null, null, null, "الدمام", null)).Code);
    }

    [Theory]
    [InlineData("123", "5678", "35514", "organization.address_number_invalid")]
    [InlineData("1234", "567A", "35514", "organization.address_number_invalid")]
    [InlineData("1234", "5678", "3551", "organization.postal_code_invalid")]
    public void Address_numbers_have_fixed_digits(string building, string additional, string postal, string code)
    {
        Assert.Equal(code, Assert.Throws<DomainException>(() =>
            LegalEntityRules.Create(Guid.NewGuid(), "SHB", "شبيل", null, null, null, "طريق", building, additional, "الحي", "الجبيل", postal)).Code);
    }

    [Fact]
    public void Tree_inherits_entities_orders_children_and_warns_once_when_the_head_office_has_none()
    {
        var hq = Guid.NewGuid();
        var dir = Guid.NewGuid();
        var p1 = Guid.NewGuid();
        var p2 = Guid.NewGuid();
        var dep = Guid.NewGuid();
        var rows = new List<OrgUnitRow>
        {
            new(new OrgUnit(p2, "P-202", "مشروع 2", OrgUnitKind.Project, hq, null, null, "active"), null, null, null, null),
            new(new OrgUnit(dep, "HQ-FIN", "المالية", OrgUnitKind.Department, hq, null, "finance", "active"), null, null, null, "المالية"),
            new(new OrgUnit(hq, "HQ", "المركز", OrgUnitKind.HeadOffice, null, null, null, "active"), null, null, null, null),
            new(new OrgUnit(dir, "DIR-E", "الشرقية", OrgUnitKind.Directorate, hq, null, null, "active"), null, null, null, null),
            new(new OrgUnit(p1, "P-101", "مشروع 1", OrgUnitKind.Project, dir, null, null, "active"), null, null, null, null),
        };

        var view = OrganizationQueries.Build(rows);

        Assert.Equal("HQ", view.Root.Code);
        Assert.Equal(["DIR-E", "P-202", "HQ-FIN"], view.Root.Children.Select(c => c.Code));
        Assert.Equal("P-101", Assert.Single(view.Root.Children[0].Children).Code);
        Assert.Equal(5, view.Units);
        Assert.Contains("عددها 5", Assert.Single(view.Warnings), StringComparison.Ordinal);

        var le = Guid.NewGuid();
        var withEntity = rows.Select(r => r with
        {
            Unit = r.Unit.Id == hq ? r.Unit with { LegalEntityId = le } : r.Unit,
            EffectiveLegalEntityId = le,
            EffectiveLegalEntityCode = "SHB",
            EffectiveLegalEntityName = "شبيل",
        }).ToList();
        var settled = OrganizationQueries.Build(withEntity);
        Assert.Empty(settled.Warnings);
        Assert.False(settled.Root.LegalEntityInherited);
        Assert.True(settled.Root.Children[0].Children[0].LegalEntityInherited);
    }
}
