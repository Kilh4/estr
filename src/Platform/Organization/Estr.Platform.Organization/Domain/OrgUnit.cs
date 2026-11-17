using System.Text.RegularExpressions;
using Estr.Kernel;

namespace Estr.Platform.Organization.Domain;

/// <summary>The administrative axis. A head office at the root; directorates are optional and can be added later.</summary>
public enum OrgUnitKind
{
    HeadOffice,
    Directorate,
    Project,
    Department,
}

public static class OrgUnitKinds
{
    public static string Code(OrgUnitKind kind) => kind switch
    {
        OrgUnitKind.HeadOffice => "head_office",
        OrgUnitKind.Directorate => "directorate",
        OrgUnitKind.Project => "project",
        OrgUnitKind.Department => "department",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    public static string Name(OrgUnitKind kind) => kind switch
    {
        OrgUnitKind.HeadOffice => "المركز الرئيسي",
        OrgUnitKind.Directorate => "مديرية",
        OrgUnitKind.Project => "مشروع",
        OrgUnitKind.Department => "إدارة",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    public static OrgUnitKind Parse(string? code) => code switch
    {
        "head_office" => OrgUnitKind.HeadOffice,
        "directorate" => OrgUnitKind.Directorate,
        "project" => OrgUnitKind.Project,
        "department" => OrgUnitKind.Department,
        _ => throw new DomainException("organization.kind_invalid", "نوع الوحدة غير معروف. اختر: مديرية (directorate) أو مشروع (project) أو إدارة (department)."),
    };
}

/// <summary>A unit as stored. Status is active or closed.</summary>
public sealed record OrgUnit(Guid Id, string Code, string Name, OrgUnitKind Kind, Guid? ParentId, Guid? LegalEntityId, string? FunctionCode, string Status)
{
    public bool IsActive => Status == "active";
}

/// <summary>The structure's rules (BR-ORG01 … BR-ORG07, docs/business-rules/organization.md).</summary>
public static partial class OrgRules
{
    public const int MaxNameLength = 200;

    /// <summary>BR-ORG02: what may sit under what. A regional level (directorate) fits between head office and projects.</summary>
    public static IReadOnlyList<OrgUnitKind> AllowedParents(OrgUnitKind child) => child switch
    {
        OrgUnitKind.HeadOffice => [],
        OrgUnitKind.Directorate => [OrgUnitKind.HeadOffice],
        OrgUnitKind.Project => [OrgUnitKind.HeadOffice, OrgUnitKind.Directorate],
        OrgUnitKind.Department => [OrgUnitKind.HeadOffice, OrgUnitKind.Directorate, OrgUnitKind.Project],
        _ => throw new ArgumentOutOfRangeException(nameof(child)),
    };

    public static void EnsureCanSitUnder(OrgUnitKind child, OrgUnitKind parent)
    {
        var allowed = AllowedParents(child);
        if (allowed.Contains(parent))
        {
            return;
        }

        if (allowed.Count == 0)
        {
            throw new DomainException("organization.second_head_office", "للمنشأة مركز رئيسي واحد، وهو موجود. أضف مديرية أو مشروعًا أو إدارة تحته.");
        }

        var names = string.Join(" أو ", allowed.Select(OrgUnitKinds.Name));
        throw new DomainException("organization.parent_kind_invalid", $"لا توضع {OrgUnitKinds.Name(child)} تحت {OrgUnitKinds.Name(parent)}. ضعها تحت: {names}.");
    }

    /// <summary>Codes are short, upper case, and unique in the tenant: P-101, HQ-FIN, DIR-EAST.</summary>
    public static string Code(string? code, string what)
    {
        var value = code?.Trim().ToUpperInvariant() ?? string.Empty;
        if (!CodePattern().IsMatch(value))
        {
            throw new DomainException("organization.code_invalid", $"رمز {what} مطلوب: حروف إنجليزية كبيرة وأرقام وشرطة، حتى 30 خانة، ويبدأ بحرف أو رقم (مثل P-101).");
        }

        return value;
    }

    public static string Name(string? name, string what)
    {
        var value = name?.Trim() ?? string.Empty;
        if (value.Length is 0 or > MaxNameLength)
        {
            throw new DomainException("organization.name_invalid", $"اسم {what} مطلوب، ولا يزيد عن {MaxNameLength} حرف.");
        }

        return value;
    }

    /// <summary>BR-ORG07: only departments carry a function, and every department has one.</summary>
    public static string? Function(OrgUnitKind kind, string? functionCode)
    {
        var value = string.IsNullOrWhiteSpace(functionCode) ? null : functionCode.Trim().ToLowerInvariant();
        if (kind == OrgUnitKind.Department && value is null)
        {
            throw new DomainException("organization.function_required", "الإدارة تحتاج وظيفة (مشتريات، معدات، مالية...). اختر وظيفة الإدارة.");
        }

        if (kind != OrgUnitKind.Department && value is not null)
        {
            throw new DomainException("organization.function_only_for_departments", "الوظيفة تُحدَّد للإدارات فقط. أنشئ إدارة تحت هذه الوحدة واجعل لها الوظيفة.");
        }

        return value;
    }

    [GeneratedRegex("^[A-Z0-9][A-Z0-9-]{0,29}$", RegexOptions.CultureInvariant)]
    private static partial Regex CodePattern();
}
