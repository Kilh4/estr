using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Estr.Kernel;

namespace Estr.Platform.Lists.Domain;

public enum ListLevel
{
    /// <summary>The product's items only; the program acts on them.</summary>
    System,

    /// <summary>The product's items plus the tenant's.</summary>
    Extensible,

    /// <summary>A list the tenant made for itself.</summary>
    User,
}

public sealed record ChoiceList(
    string Code, string Name, string Description, ListLevel Level, string Module, bool IsProduct, bool BehaviorRequired, int MaxItems);

/// <summary>An item in force from <see cref="ValidFrom"/> up to, not including, <see cref="ValidTo"/>.</summary>
public sealed record ChoiceItem(
    string ListCode, string Code, string Name, string Description, int SortOrder, bool IsProduct, string? BehavesLike,
    DateOnly ValidFrom, DateOnly? ValidTo)
{
    public bool InForceOn(DateOnly day) => ValidFrom <= day && (ValidTo is null || day < ValidTo.Value);

    /// <summary>Ended: no longer in force today or later. Future items are not ended.</summary>
    public bool EndedBy(DateOnly day) => ValidTo is { } end && end <= day;

    /// <summary>The product item whose meaning applies (BR-LST05).</summary>
    public string? Behavior => IsProduct ? Code : BehavesLike;

    // No end is unbounded, not DateOnly.MaxValue (exclusive): an item starting on the last date still overlaps (AUDIT-B LST-1).
    public bool Overlaps(DateOnly from, DateOnly? to) =>
        (to is null || ValidFrom < to.Value) && (ValidTo is null || from < ValidTo.Value);
}

/// <summary>The rules of slice 12 (docs/business-rules/lists.md), free of storage.</summary>
public static partial class ChoiceRules
{
    /// <summary>Every code the tenant makes starts with this; product codes never do (BR-LST02).</summary>
    public const string TenantPrefix = "x_";

    public const int MaxTenantLists = 200;

    public const int TenantListItems = 200;

    public static string LevelCode(ListLevel level) => level switch
    {
        ListLevel.System => "system",
        ListLevel.Extensible => "extensible",
        ListLevel.User => "user",
        _ => throw new ArgumentOutOfRangeException(nameof(level)),
    };

    public static ListLevel ParseLevel(string code) => code switch
    {
        "system" => ListLevel.System,
        "extensible" => ListLevel.Extensible,
        "user" => ListLevel.User,
        _ => throw new InvalidOperationException($"Unknown list level '{code}'."),
    };

    public static string LevelName(ListLevel level) => level switch
    {
        ListLevel.System => "قائمة نظام",
        ListLevel.Extensible => "قائمة قابلة للإضافة",
        ListLevel.User => "قائمة المنشأة",
        _ => throw new ArgumentOutOfRangeException(nameof(level)),
    };

    /// <summary>
    /// A tenant code from what the user typed, or the next free generated one. The prefix is added, never typed: what the
    /// user writes as "funding" is stored as "x_funding", so it cannot take the product's "funding" (BR-LST02).
    /// </summary>
    public static string TenantCode(string? requested, Func<string, bool> taken, string what, int maxLength)
    {
        ArgumentNullException.ThrowIfNull(taken);
        var room = maxLength - TenantPrefix.Length;
        if (string.IsNullOrWhiteSpace(requested))
        {
            for (var n = 1; ; n++)
            {
                var generated = TenantPrefix + n.ToString(CultureInfo.InvariantCulture);
                if (!taken(generated))
                {
                    return generated;
                }
            }
        }

        var typed = requested.Trim().ToLowerInvariant();
        if (typed.StartsWith(TenantPrefix, StringComparison.Ordinal))
        {
            typed = typed[TenantPrefix.Length..];
        }

        if (typed.Length == 0 || typed.Length > room || !CodePattern().IsMatch(typed))
        {
            throw new DomainException("lists.code_invalid",
                $"رمز {what} حروف إنجليزية صغيرة وأرقام وشرطة سفلية، يبدأ بحرف، وطوله حتى {room}. أو اتركه فارغًا ليُولَّد.");
        }

        var code = TenantPrefix + typed;
        if (taken(code))
        {
            throw new DomainException("lists.code_taken", $"الرمز {code} مستخدم في {what} أخرى. اختر رمزًا آخر.");
        }

        return code;
    }

    /// <summary>The visible limit of a name, in characters as the reader sees them (graphemes; owner, D105, 2026-12-09).</summary>
    public const int MaxNameCharacters = 100;

    /// <summary>The storage limit of a name in UTF-16 units, apart from the visible one; the tables check the same bound.</summary>
    public const int MaxStoredNameUnits = 400;

    public static string Name(string? value, string what)
    {
        var name = Collapse(value);
        var visible = name.Length == 0 ? 0 : new StringInfo(name).LengthInTextElements;
        if (visible is 0 or > MaxNameCharacters)
        {
            throw new DomainException("lists.name_invalid", $"اكتب اسم {what}، حتى {MaxNameCharacters} حرف.");
        }

        if (name.Length > MaxStoredNameUnits)
        {
            throw new DomainException("lists.name_too_long_to_store", $"اسم {what} أطول مما يُحفظ: قلّل الرموز المركّبة فيه.");
        }

        return name;
    }

    public static string Description(string? value)
    {
        var text = (value ?? string.Empty).Trim();
        if (text.Length > 500)
        {
            throw new DomainException("lists.description_too_long", "الوصف حتى 500 حرف.");
        }

        return text;
    }

    public static int SortOrder(int? value, IEnumerable<ChoiceItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        var order = value ?? (items.Select(i => i.SortOrder).DefaultIfEmpty(0).Max() + 10);
        if (order is < 0 or > 1_000_000)
        {
            throw new DomainException("lists.sort_order_invalid", "الترتيب رقم من 0 إلى مليون.");
        }

        return order;
    }

    /// <summary>A new item starts today or later: validity is never granted to the past (BR-LST04).</summary>
    public static DateOnly ValidFrom(DateOnly? requested, DateOnly today)
    {
        var from = requested ?? today;
        if (from < today)
        {
            throw new DomainException("lists.start_in_past", "لا يبدأ عنصر بتاريخ مضى. اختر اليوم أو تاريخًا قادمًا.");
        }

        return from;
    }

    /// <summary>An end is today or later, after the start: what was already chosen stays valid on its date (BR-LST04).</summary>
    public static DateOnly? ValidTo(DateOnly? requested, DateOnly from, DateOnly today)
    {
        if (requested is not { } to)
        {
            return null;
        }

        if (to < today)
        {
            throw new DomainException("lists.end_in_past", "لا يُنهى عنصر بتاريخ مضى، فما اختير به قبل اليوم يبقى صحيحًا. اختر اليوم أو تاريخًا قادمًا.");
        }

        if (to <= from)
        {
            throw new DomainException("lists.end_before_start", "تاريخ الإنهاء بعد تاريخ البدء.");
        }

        return to;
    }

    /// <summary>
    /// A change of end date. An item that already ended before today keeps its end: reopening or moving it would make it
    /// valid, after the fact, on days it was not (BR-LST04).
    /// </summary>
    public static DateOnly? NewEnd(DateOnly? current, DateOnly? requested, DateOnly from, DateOnly today)
    {
        if (requested == current)
        {
            return current;
        }

        if (current is { } ended && ended < today)
        {
            throw new DomainException("lists.end_passed", $"انتهى هذا العنصر في {Day(ended)}، فلا يُغيَّر إنهاؤه بأثر رجعي. أضف عنصرًا جديدًا إن عاد الخيار.");
        }

        return ValidTo(requested, from, today);
    }

    /// <summary>Two names are the same when they differ only in spaces, letter case or tatweel.</summary>
    public static string NameKey(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return Collapse(name.Replace("ـ", string.Empty, StringComparison.Ordinal)).ToLowerInvariant();
    }

    /// <summary>BR-LST07: no other item of the list with the same name is in force in any part of the range.</summary>
    public static void EnsureNameFree(IEnumerable<ChoiceItem> items, string name, DateOnly from, DateOnly? to, string? except)
    {
        ArgumentNullException.ThrowIfNull(items);
        var key = NameKey(name);
        var clash = items.FirstOrDefault(i => i.Code != except && NameKey(i.Name) == key && i.Overlaps(from, to));
        if (clash is not null)
        {
            throw new DomainException("lists.name_taken", $"في القائمة عنصر بالاسم نفسه في الفترة نفسها ({clash.Code}). اختر اسمًا آخر أو أنهِ ذاك أولًا.");
        }
    }

    /// <summary>BR-LST01, BR-LST03: who may add to a list.</summary>
    public static void EnsureCanAdd(ChoiceList list, int itemsNow)
    {
        ArgumentNullException.ThrowIfNull(list);
        if (list.Level == ListLevel.System)
        {
            throw new DomainException("lists.system_list", $"«{list.Name}» قائمة نظام يعمل البرنامج على عناصرها، فلا تُضاف لها عناصر.");
        }

        if (itemsNow >= list.MaxItems)
        {
            throw new DomainException("lists.list_full", $"«{list.Name}» بلغت حدها ({list.MaxItems} عنصرًا). أنهِ ما لا يُستعمل بدل إضافة المزيد.");
        }
    }

    /// <summary>BR-LST03: the product's items change only with the product.</summary>
    public static void EnsureCanChange(ChoiceItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.IsProduct)
        {
            throw new DomainException("lists.product_item_fixed", $"«{item.Name}» من عناصر البرنامج ولا يُعدَّل ولا يُنهى. أضف عنصرًا خاصًا بمنشأتك إن احتجت.");
        }
    }

    /// <summary>
    /// BR-LST05: a tenant item may behave like a product item in force today of the same list; where the program acts on the
    /// items (behaviour required) it must. Tenant lists carry no behaviour.
    /// </summary>
    public static string? BehavesLike(ChoiceList list, string? requested, IReadOnlyList<ChoiceItem> items, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(items);
        var code = string.IsNullOrWhiteSpace(requested) ? null : requested.Trim();
        if (code is null)
        {
            if (list.BehaviorRequired)
            {
                var choices = string.Join("، ", items.Where(i => i.IsProduct && i.InForceOn(today)).Select(i => $"{i.Name} ({i.Code})"));
                throw new DomainException("lists.behavior_required", $"البرنامج يعمل على عناصر «{list.Name}»، فاختر أيّ عناصره يُعامَل هذا مثله: {choices}.");
            }

            return null;
        }

        if (list.Level != ListLevel.Extensible)
        {
            throw new DomainException("lists.behavior_not_applicable", "قوائم المنشأة لا يعمل عليها البرنامج، فلا يُحدَّد لعناصرها سلوك.");
        }

        var target = items.FirstOrDefault(i => i.Code == code && i.IsProduct);
        if (target is null || !target.InForceOn(today))
        {
            throw new DomainException("lists.behavior_unknown", $"«{code}» ليس من عناصر البرنامج السارية في «{list.Name}». اختر من عناصر البرنامج.");
        }

        return target.Code;
    }

    /// <summary>For a value chosen on a date (the <c>IChoiceLists.ResolveAsync</c> contract).</summary>
    public static ChoiceItem InForce(ChoiceList list, ChoiceItem? item, string requested, DateOnly onDate)
    {
        ArgumentNullException.ThrowIfNull(list);
        if (item is null)
        {
            throw new DomainException("lists.item_unknown", $"«{requested}» ليس من عناصر «{list.Name}». اختر من القائمة.");
        }

        if (!item.InForceOn(onDate))
        {
            var when = item.ValidFrom > onDate
                ? $"يبدأ في {Day(item.ValidFrom)}"
                : $"انتهى في {Day(item.ValidTo!.Value)}";
            throw new DomainException("lists.item_not_in_force", $"«{item.Name}» في «{list.Name}» غير سارٍ في {Day(onDate)} ({when}). اختر عنصرًا ساريًا.");
        }

        return item;
    }

    /// <summary>Gregorian ISO date whatever the thread's culture (ar-SA would print the Hijri calendar).</summary>
    public static string Day(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Collapse(string? value)
    {
        var text = (value ?? string.Empty).Trim();
        var sb = new StringBuilder(text.Length);
        var space = false;
        foreach (var c in text)
        {
            if (char.IsWhiteSpace(c))
            {
                space = true;
                continue;
            }

            if (space && sb.Length > 0)
            {
                sb.Append(' ');
            }

            space = false;
            sb.Append(c);
        }

        return sb.ToString();
    }

    [GeneratedRegex("^[a-z][a-z0-9_]*$", RegexOptions.CultureInvariant)]
    private static partial Regex CodePattern();
}
