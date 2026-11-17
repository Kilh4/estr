using System.Text.RegularExpressions;
using Estr.Kernel;

namespace Estr.Platform.Organization.Domain;

/// <summary>Saudi national address of a legal entity. Building and additional numbers are four digits; the postal code five.</summary>
public sealed record NationalAddress(string Street, string BuildingNumber, string AdditionalNumber, string District, string City, string PostalCode);

/// <summary>The legal axis: who issues tax invoices and owns the books (BR-ORG01).</summary>
public sealed record LegalEntity(Guid Id, string Code, string Name, string? NameEn, string? VatNumber, string? CrNumber, NationalAddress? Address, string Status)
{
    public bool IsActive => Status == "active";
}

public static partial class LegalEntityRules
{
    /// <summary>
    /// Validates and normalises a new legal entity. A VAT number follows BR-KSA-40 (15 digits, first and last 3), and a
    /// VAT-registered entity needs its full national address because every tax invoice carries it (BR-KSA-09, BR-KSA-64).
    /// </summary>
    public static LegalEntity Create(Guid id, string? code, string? name, string? nameEn, string? vatNumber, string? crNumber,
        string? street, string? buildingNumber, string? additionalNumber, string? district, string? city, string? postalCode)
    {
        var vat = Blank(vatNumber);
        if (vat is not null && !VatPattern().IsMatch(vat))
        {
            throw new DomainException("organization.vat_invalid", "الرقم الضريبي 15 رقمًا، يبدأ بـ3 وينتهي بـ3 (مثل 300000000000003). صحّحه أو اتركه فارغًا إن لم يكن الكيان مسجلًا في ضريبة القيمة المضافة.");
        }

        var cr = Blank(crNumber);
        if (cr is not null && !CrPattern().IsMatch(cr))
        {
            throw new DomainException("organization.cr_invalid", "رقم السجل التجاري 10 أرقام. صحّحه أو اتركه فارغًا.");
        }

        var english = Blank(nameEn);
        if (english is { Length: > OrgRules.MaxNameLength })
        {
            throw new DomainException("organization.name_invalid", $"الاسم الإنجليزي لا يزيد عن {OrgRules.MaxNameLength} حرف.");
        }

        var address = Address(street, buildingNumber, additionalNumber, district, city, postalCode, required: vat is not null);
        return new LegalEntity(id, OrgRules.Code(code, "الكيان القانوني"), OrgRules.Name(name, "الكيان القانوني"), english, vat, cr, address, "active");
    }

    private static NationalAddress? Address(string? street, string? building, string? additional, string? district, string? city, string? postal, bool required)
    {
        var parts = new[] { Blank(street), Blank(building), Blank(additional), Blank(district), Blank(city), Blank(postal) };
        if (parts.All(p => p is null) && !required)
        {
            return null;
        }

        var missing = new List<string>();
        void Need(string? value, string label)
        {
            if (value is null)
            {
                missing.Add(label);
            }
        }

        Need(parts[0], "الشارع");
        Need(parts[1], "رقم المبنى");
        Need(parts[2], "الرقم الإضافي");
        Need(parts[3], "الحي");
        Need(parts[4], "المدينة");
        Need(parts[5], "الرمز البريدي");
        if (missing.Count > 0)
        {
            var why = required ? "الكيان المسجل في الضريبة يحتاج العنوان الوطني كاملًا لأنه يظهر في كل فاتورة. " : "العنوان إن أُدخل يُدخل كاملًا. ";
            throw new DomainException("organization.address_incomplete", why + "الناقص: " + string.Join("، ", missing) + ".");
        }

        if (!FourDigits().IsMatch(parts[1]!) || !FourDigits().IsMatch(parts[2]!))
        {
            throw new DomainException("organization.address_number_invalid", "رقم المبنى والرقم الإضافي أربعة أرقام لكل منهما، كما في العنوان الوطني.");
        }

        if (!FiveDigits().IsMatch(parts[5]!))
        {
            throw new DomainException("organization.postal_code_invalid", "الرمز البريدي خمسة أرقام.");
        }

        if (parts[0]!.Length > 200 || parts[3]!.Length > 100 || parts[4]!.Length > 100)
        {
            throw new DomainException("organization.address_too_long", "الشارع حتى 200 حرف، والحي والمدينة حتى 100 حرف لكل منهما.");
        }

        return new NationalAddress(parts[0]!, parts[1]!, parts[2]!, parts[3]!, parts[4]!, parts[5]!);
    }

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    [GeneratedRegex("^3[0-9]{13}3$", RegexOptions.CultureInvariant)]
    private static partial Regex VatPattern();

    [GeneratedRegex("^[0-9]{10}$", RegexOptions.CultureInvariant)]
    private static partial Regex CrPattern();

    [GeneratedRegex("^[0-9]{4}$", RegexOptions.CultureInvariant)]
    private static partial Regex FourDigits();

    [GeneratedRegex("^[0-9]{5}$", RegexOptions.CultureInvariant)]
    private static partial Regex FiveDigits();
}
