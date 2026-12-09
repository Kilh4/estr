using System.Text.RegularExpressions;
using Estr.Kernel;

namespace Estr.Platform.Workflow.Domain;

/// <summary>A step of a route version: who decides (a role over the request's unit) and for which amounts.</summary>
public sealed record RouteStep(int No, string Name, string RoleCode, Money MinAmount, Money? MaxAmount)
{
    /// <summary>Both limits included. Comparing across currencies is refused (money.currency_mismatch), never answered.</summary>
    public bool AppliesTo(Money amount) => amount >= MinAmount && (MaxAmount is null || amount <= MaxAmount);
}

public enum StepStatus
{
    Skipped,
    Waiting,
    Pending,
    Approved,
    Rejected,
    NotReached,
}

/// <summary>A step of a request, frozen from the route version when it was sent. <c>ApprovedAmount</c>: what an approval let through.</summary>
public sealed record PlannedStep(RouteStep Step, StepStatus Status, Guid? ActedBy, DateTimeOffset? ActedAt, string Comment, Money? ApprovedAmount)
{
    // No optional Money parameter: a default argument is a default(Money) (ESTR0001), so the short form is its own constructor.
    public PlannedStep(RouteStep step, StepStatus status, Guid? actedBy, DateTimeOffset? actedAt, string comment)
        : this(step, status, actedBy, actedAt, comment, null)
    {
    }
}

/// <summary>A step as the definer sends it; amounts are SAR text.</summary>
public sealed record StepInput(string? Name, string? RoleCode, string? MinAmount, string? MaxAmount);

/// <summary>The rules of slice 13 (docs/business-rules/workflow.md), free of storage.</summary>
public static partial class ApprovalRules
{
    public const int MaxSteps = 10;

    /// <summary>The exception kind for a step nobody may decide (BR-WF11).</summary>
    public const string NoApproverKind = "workflow.no_approver";

    /// <summary>How long the owner has to settle it. Calendar days for now; the Friday-Saturday work calendar is TD-047.</summary>
    public static readonly TimeSpan ExceptionDue = TimeSpan.FromDays(2);

    public static string StatusCode(StepStatus status) => status switch
    {
        StepStatus.Skipped => "skipped",
        StepStatus.Waiting => "waiting",
        StepStatus.Pending => "pending",
        StepStatus.Approved => "approved",
        StepStatus.Rejected => "rejected",
        StepStatus.NotReached => "not_reached",
        _ => throw new ArgumentOutOfRangeException(nameof(status)),
    };

    public static StepStatus ParseStatus(string code) => code switch
    {
        "skipped" => StepStatus.Skipped,
        "waiting" => StepStatus.Waiting,
        "pending" => StepStatus.Pending,
        "approved" => StepStatus.Approved,
        "rejected" => StepStatus.Rejected,
        "not_reached" => StepStatus.NotReached,
        _ => throw new InvalidOperationException($"Unknown step status '{code}'."),
    };

    /// <summary>SAR text, at most two decimals, never negative: "1500", "1500.5", "1500.50" (constitution 2: no floating point).</summary>
    public static Money Amount(string? text, string what)
    {
        var value = (text ?? string.Empty).Trim();
        if (!AmountPattern().IsMatch(value))
        {
            throw new DomainException("workflow.amount_invalid", $"{what} مبلغ بالريال، أرقام إنجليزية، وحتى خانتين بعد الفاصلة (مثل 1500.00).");
        }

        return Money.Parse(value, Currency.Sar);
    }

    public static string AmountText(Money amount) => amount.ToAmountText();

    /// <summary>BR-WF02: one to ten steps, each with a name, a role, and an amount range.</summary>
    public static IReadOnlyList<RouteStep> Steps(IReadOnlyList<StepInput>? input)
    {
        if (input is null || input.Count is 0 or > MaxSteps)
        {
            throw new DomainException("workflow.steps_count", $"المسار يحتاج من خطوة واحدة إلى {MaxSteps} خطوات.");
        }

        var steps = new List<RouteStep>(input.Count);
        for (var i = 0; i < input.Count; i++)
        {
            var s = input[i];
            var no = i + 1;
            var name = (s.Name ?? string.Empty).Trim();
            if (name.Length is 0 or > 80)
            {
                throw new DomainException("workflow.step_name", $"اكتب اسم الخطوة {no}، حتى 80 حرفًا.");
            }

            var role = (s.RoleCode ?? string.Empty).Trim();
            if (role.Length == 0)
            {
                throw new DomainException("workflow.step_role", $"اختر الدور الذي يعتمد الخطوة «{name}».");
            }

            var min = string.IsNullOrWhiteSpace(s.MinAmount) ? Money.Zero(Currency.Sar) : Amount(s.MinAmount, $"الحد الأدنى للخطوة «{name}»");
            Money? max = string.IsNullOrWhiteSpace(s.MaxAmount) ? null : Amount(s.MaxAmount, $"الحد الأعلى للخطوة «{name}»");
            if (max is not null && max < min)
            {
                throw new DomainException("workflow.step_range", $"في الخطوة «{name}» الحد الأعلى أقل من الأدنى.");
            }

            steps.Add(new RouteStep(no, name, role, min, max));
        }

        return steps;
    }

    /// <summary>
    /// BR-WF17 (owner decision W2, 2026-11-25): a request with no amount (zero) passes every step of the route. Nobody can say
    /// which amount range an amountless request belongs to, so no step is skipped for it.
    /// </summary>
    public static bool StepApplies(RouteStep step, Money amount)
    {
        ArgumentNullException.ThrowIfNull(step);
        ArgumentNullException.ThrowIfNull(amount);
        return amount.IsZero || step.AppliesTo(amount);
    }

    /// <summary>
    /// BR-WF03, BR-WF17: the plan of a request. For a request with an amount, steps outside it are skipped; for an amountless one,
    /// none is. The first applying step is pending, the rest wait. No step applying is refused, never approved silently
    /// (ADR-approval-auto-and-postpone is still open).
    /// </summary>
    public static IReadOnlyList<PlannedStep> Plan(IReadOnlyList<RouteStep> steps, Money amount, string routeName)
    {
        ArgumentNullException.ThrowIfNull(steps);
        var first = true;
        var plan = new List<PlannedStep>(steps.Count);
        foreach (var step in steps.OrderBy(s => s.No))
        {
            var status = !StepApplies(step, amount) ? StepStatus.Skipped : first ? StepStatus.Pending : StepStatus.Waiting;
            first &= status == StepStatus.Skipped;
            plan.Add(new PlannedStep(step, status, null, null, string.Empty));
        }

        if (first)
        {
            throw new DomainException("workflow.no_applicable_step",
                $"لا خطوة في مسار «{routeName}» تشمل مبلغ {AmountText(amount)} {CurrencyName(amount.Currency)}، فلا يُرسل الطلب ولا يُعتمد آليًا. يصحح مسؤول المسارات حدود الخطوات.");
        }

        return plan;
    }

    /// <summary>
    /// BR-WF04, BR-WF05 (constitution 6): the requester never decides their request, and nobody approves two steps of it.
    /// No role, not even the system administrator's, passes over this.
    /// </summary>
    public static void EnsureSeparateDuties(Guid actor, Guid requestedBy, IEnumerable<PlannedStep> plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (actor == requestedBy)
        {
            throw new DomainException("workflow.self_approval", "لا يقرر صاحب الطلب في طلبه (فصل المهام). يقرره من يحمل دور الخطوة غيرك، ولك أن تسحب الطلب.");
        }

        if (plan.Any(p => p.Status == StepStatus.Approved && p.ActedBy == actor))
        {
            throw new DomainException("workflow.second_step", "اعتمدتَ خطوة سابقة من هذا الطلب، فالخطوة التالية يقررها شخص آخر.");
        }
    }

    /// <summary>What stands approved so far: the last approving step's amount, or the whole amount before any approval.</summary>
    public static Money ApprovedSoFar(IEnumerable<PlannedStep> plan, Money requested)
    {
        ArgumentNullException.ThrowIfNull(plan);
        return plan.Where(p => p.Status == StepStatus.Approved && p.ApprovedAmount is not null).OrderBy(p => p.Step.No).LastOrDefault()?.ApprovedAmount ?? requested;
    }

    /// <summary>
    /// BR-WF16: a partial approval lets through less than what stands so far, more than nothing; a later step can only lower it.
    /// </summary>
    public static Money PartialAmount(string? text, Money soFar)
    {
        var amount = Amount(text, "المبلغ المعتمد جزئيًا");
        if (amount.IsZero || amount.IsNegative || amount >= soFar)
        {
            throw new DomainException("workflow.partial_amount", $"الاعتماد الجزئي بمبلغ أكبر من صفر وأقل من {AmountText(soFar)} {CurrencyName(soFar.Currency)}. للمبلغ كله اختر «اعتماد».");
        }

        return amount;
    }

    /// <summary>The end of a fully approved request: approved when nothing was cut, partially approved otherwise.</summary>
    public static string ApprovedOutcome(Money approved, Money requested) => approved == requested ? "approved" : "partially_approved";

    /// <summary>The next step after an approval, or null when the request is fully approved.</summary>
    public static PlannedStep? Next(IReadOnlyList<PlannedStep> plan, int afterNo) =>
        plan.Where(p => p.Step.No > afterNo && p.Status == StepStatus.Waiting).OrderBy(p => p.Step.No).FirstOrDefault();

    public static string Comment(string? text, bool required)
    {
        var comment = (text ?? string.Empty).Trim();
        if (required && comment.Length == 0)
        {
            throw new DomainException("workflow.reason_required", "اكتب سبب الرفض، فصاحب الطلب يقرؤه.");
        }

        if (comment.Length > 1000)
        {
            throw new DomainException("workflow.comment_too_long", "الملاحظة حتى 1000 حرف.");
        }

        return comment;
    }

    /// <summary>A new version starts now or later, after the version before it (target-architecture §17.1.8).</summary>
    public static DateTimeOffset EffectiveFrom(DateTimeOffset? requested, DateTimeOffset now, DateTimeOffset? previous)
    {
        // Any offset the client sent is the same instant; it is kept as UTC, at PostgreSQL's microsecond precision (as
        // Clock.Now is), so the version reads back equal and the order test below judges what is stored.
        var from = requested is { } r ? Microseconds(r) : now;
        if (from < now.AddMinutes(-1))
        {
            throw new DomainException("workflow.effective_in_past", "لا تبدأ نسخة مسار في وقت مضى، فالطلبات المرسلة سابقًا تبقى على نسختها. اختر الآن أو وقتًا قادمًا.");
        }

        if (previous is { } p && from <= p)
        {
            throw new DomainException("workflow.effective_order", "النسخة الجديدة تبدأ بعد بدء النسخة التي قبلها.");
        }

        return from < now ? now : from;
    }

    /// <summary>The same instant at offset zero, truncated to the microsecond that timestamptz keeps.</summary>
    public static DateTimeOffset Microseconds(DateTimeOffset value) => new(value.UtcTicks - (value.UtcTicks % 10), TimeSpan.Zero);

    /// <summary>The readable difference between two versions, one Arabic sentence per change (target-architecture §17.1.8).</summary>
    public static IReadOnlyList<string> Diff(IReadOnlyList<RouteStep> before, IReadOnlyList<RouteStep> after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        var changes = new List<string>();
        for (var no = 1; no <= Math.Max(before.Count, after.Count); no++)
        {
            var a = before.FirstOrDefault(s => s.No == no);
            var b = after.FirstOrDefault(s => s.No == no);
            if (a is null && b is not null)
            {
                changes.Add($"أضيفت الخطوة {no} «{b.Name}» للدور {b.RoleCode} ({Range(b)}).");
            }
            else if (a is not null && b is null)
            {
                changes.Add($"حُذفت الخطوة {no} «{a.Name}».");
            }
            else if (a is not null && b is not null)
            {
                if (a.Name != b.Name)
                {
                    changes.Add($"الخطوة {no}: الاسم من «{a.Name}» إلى «{b.Name}».");
                }

                if (a.RoleCode != b.RoleCode)
                {
                    changes.Add($"الخطوة {no}: الدور من {a.RoleCode} إلى {b.RoleCode}.");
                }

                if (a.MinAmount != b.MinAmount || a.MaxAmount != b.MaxAmount)
                {
                    changes.Add($"الخطوة {no}: المبالغ من ({Range(a)}) إلى ({Range(b)}).");
                }
            }
        }

        return changes.Count == 0 ? ["لا فرق في الخطوات."] : changes;
    }

    public static string Range(RouteStep s) =>
        s.MaxAmount is { } max ? $"من {AmountText(s.MinAmount)} إلى {AmountText(max)} {CurrencyName(s.MinAmount.Currency)}" : $"من {AmountText(s.MinAmount)} {CurrencyName(s.MinAmount.Currency)} فأكثر";

    /// <summary>The one place that names a currency in Arabic for views and messages; an unknown code shows as itself.</summary>
    public static string CurrencyName(Currency currency)
    {
        ArgumentNullException.ThrowIfNull(currency);
        return currency == Currency.Sar ? "ريال" : currency.Code;
    }

    [GeneratedRegex(@"^[0-9]{1,15}(\.[0-9]{1,2})?$", RegexOptions.CultureInvariant)]
    private static partial Regex AmountPattern();
}
