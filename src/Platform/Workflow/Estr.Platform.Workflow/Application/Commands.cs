using System.Text.Json;
using Estr.Application;
using Estr.Kernel;
using Estr.Platform.Access.Contracts;
using Estr.Platform.Workflow.Contracts;
using Estr.Platform.Workflow.Domain;

namespace Estr.Platform.Workflow.Application;

public sealed record DefineRoute(string? DocumentType, Guid? ScopeUnitId, string? Name, IReadOnlyList<StepInput>? Steps, DateTimeOffset? EffectiveFrom);

public sealed record ReviseRoute(IReadOnlyList<StepInput>? Steps, DateTimeOffset? EffectiveFrom, string? Note);

public sealed record Decide(string? Decision, string? Comment, int? Step);

public sealed record NewGeneralRequest(Guid? UnitId, string? Subject, string? Details, string? Amount);

public sealed record Withdraw(string? Reason);

/// <summary>Defining routes (BR-WF01, BR-WF02, BR-WF07). Company-wide permission; every change is a new dated version.</summary>
public sealed class RouteCommands(IUnitOfWorkFactory units, IWorkflowStore store, IAccessGuard access, IRoleDirectory roles, WorkflowViews views, TimeProvider clock)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public Task<CommandResult> DefineAsync(ICommandContext context, DefineRoute command, string idempotencyKey, CancellationToken cancellationToken)
    {
        const string operation = "workflow.route.define";
        return IdempotentCommand.RunAsync(units, context, idempotencyKey, operation, RequestFingerprint.Of(command), async unit =>
        {
            await access.DemandCompanyAsync(unit, context, WorkflowPermissions.RoutesManage, cancellationToken);
            var type = (command.DocumentType ?? string.Empty).Trim();
            _ = await store.DocumentTypeNameAsync(unit, type, cancellationToken)
                ?? throw new DomainException("workflow.document_type_unknown", $"«{type}» ليس من أنواع المستندات التي تُرسل للاعتماد.");
            if (command.ScopeUnitId is not { } scope || !await store.ActiveUnitAsync(unit, scope, cancellationToken))
            {
                throw new DomainException("workflow.scope_unknown", "اختر وحدة قائمة من هيكل الشركة يسري عليها المسار وعلى ما تحتها.");
            }

            var name = (command.Name ?? string.Empty).Trim();
            if (name.Length is 0 or > 100)
            {
                throw new DomainException("workflow.route_name", "اكتب اسم المسار، حتى 100 حرف.");
            }

            var steps = await ValidStepsAsync(unit, command.Steps, cancellationToken);
            await store.LockRoutesAsync(unit, type, cancellationToken);
            if (await store.RouteAtAsync(unit, type, scope, cancellationToken) is { } existing)
            {
                throw new DomainException("workflow.route_exists", $"لهذا النوع مسار في هذه الوحدة («{existing.Name}»). أضف له نسخة جديدة بدل مسار ثانٍ.");
            }

            var now = Now();
            var route = new RouteRow(Guid.NewGuid(), type, scope, name, now, context.Actor);
            var version = new RouteVersionRow(route.Id, 1, ApprovalRules.EffectiveFrom(command.EffectiveFrom, now, null), string.Empty, now, context.Actor, steps);
            await store.InsertRouteAsync(unit, route, cancellationToken);
            await store.InsertVersionAsync(unit, version, cancellationToken);
            var view = await views.RouteAsync(unit, route.Id, cancellationToken);
            await unit.AuditAsync(new AuditEntry(operation, "approval_route", route.Id.ToString(), view), cancellationToken);
            return new StoredResponse(201, JsonSerializer.Serialize(view, Json));
        }, cancellationToken);
    }

    public Task<CommandResult> ReviseAsync(ICommandContext context, Guid routeId, ReviseRoute command, string idempotencyKey, CancellationToken cancellationToken)
    {
        const string operation = "workflow.route.revise";
        return IdempotentCommand.RunAsync(units, context, idempotencyKey, operation, RequestFingerprint.Of(new { routeId, command }), async unit =>
        {
            await access.DemandCompanyAsync(unit, context, WorkflowPermissions.RoutesManage, cancellationToken);
            var route = await store.RouteAsync(unit, routeId, cancellationToken)
                ?? throw new NotFoundException("workflow.route_unknown", "المسار غير موجود.");
            var steps = await ValidStepsAsync(unit, command.Steps, cancellationToken);
            var note = (command.Note ?? string.Empty).Trim();
            if (note.Length > 500)
            {
                throw new DomainException("workflow.note_too_long", "سبب التعديل حتى 500 حرف.");
            }

            await store.LockRoutesAsync(unit, route.DocumentType, cancellationToken);
            var last = (await store.VersionsAsync(unit, route.Id, cancellationToken))[^1];
            var changes = ApprovalRules.Diff(last.Steps, steps);
            if (last.Steps.SequenceEqual(steps))
            {
                throw new DomainException("workflow.no_change", "الخطوات كما هي في النسخة الأخيرة، فلا نسخة جديدة.");
            }

            var now = Now();
            var version = new RouteVersionRow(route.Id, last.Version + 1, ApprovalRules.EffectiveFrom(command.EffectiveFrom, now, last.EffectiveFrom), note, now, context.Actor, steps);
            await store.InsertVersionAsync(unit, version, cancellationToken);
            var view = await views.RouteAsync(unit, route.Id, cancellationToken);
            await unit.AuditAsync(new AuditEntry(operation, "approval_route", route.Id.ToString(), new { version = version.Version, changes, note }), cancellationToken);
            return new StoredResponse(201, JsonSerializer.Serialize(view, Json));
        }, cancellationToken);
    }

    /// <summary>BR-WF02: every step names a role that exists and carries the decision permission.</summary>
    private async Task<IReadOnlyList<RouteStep>> ValidStepsAsync(IUnitOfWork unit, IReadOnlyList<StepInput>? input, CancellationToken cancellationToken)
    {
        var steps = ApprovalRules.Steps(input);
        foreach (var step in steps)
        {
            var role = await roles.RoleAsync(unit, step.RoleCode, cancellationToken)
                ?? throw new DomainException("workflow.role_unknown", $"الدور «{step.RoleCode}» في الخطوة «{step.Name}» غير موجود.");
            if (!role.Permissions.Contains(WorkflowPermissions.TasksDecide))
            {
                throw new DomainException("workflow.role_cannot_decide", $"دور «{role.Name}» لا يحمل صلاحية القرار في الاعتماد، فلا يُسند إليه خطوة. اختر دورًا يحملها مثل «معتمِد».");
            }
        }

        return steps;
    }

    private DateTime Now() => Clock.Now(clock);
}

/// <summary>
/// The engine (BR-WF03 … BR-WF06). Sending freezes the plan; a decision is checked against the step's role over the
/// request's unit and against separation of duties; the outcome is an event the owning module applies.
/// </summary>
public sealed class ApprovalEngine(IUnitOfWorkFactory units, IWorkflowStore store, IAccessGuard access, IRoleDirectory roles, WorkflowViews views, TimeProvider clock) : IApprovals
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<ApprovalStarted> SubmitAsync(IUnitOfWork unit, ICommandContext context, ApprovalSubmission submission, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(submission);
        var requester = Actors.UserId(context.Actor)
            ?? throw new AccessDeniedException("workflow.requester_unknown", "يُرسل الطلب للاعتماد مستخدمٌ داخل باسمه.");
        var typeName = await store.DocumentTypeNameAsync(unit, submission.DocumentType, cancellationToken)
            ?? throw new InvalidOperationException($"No document type '{submission.DocumentType}': a module registers its types in its migration.");
        var amount = ApprovalRules.Amount(submission.Amount, "المبلغ");
        var reference = submission.DocumentRef.Trim();
        if (reference.Length is 0 or > 120)
        {
            throw new DomainException("workflow.reference_invalid", "وصف المستند للاعتماد من 1 إلى 120 حرفًا.");
        }

        if (await store.HasOpenRequestAsync(unit, submission.DocumentType, submission.DocumentId, cancellationToken))
        {
            throw new DomainException("workflow.already_pending", "هذا المستند بانتظار الاعتماد من قبل.");
        }

        var now = Clock.Now(clock);
        var route = await store.ApplicableRouteAsync(unit, submission.DocumentType, submission.UnitId, now, cancellationToken)
            ?? throw new DomainException("workflow.no_route", $"لا مسار اعتماد لـ«{typeName}» في هذه الوحدة ولا فيما فوقها، فلا يُرسل ولا يُعتمد آليًا. يعرّفه مسؤول مسارات الاعتماد.");
        var plan = ApprovalRules.Plan(route.Steps, amount, route.Name);
        var request = new RequestRow(Guid.NewGuid(), submission.DocumentType, submission.DocumentId, reference, submission.UnitId, amount, requester, now,
            route.RouteId, route.Version, "pending", null);
        await store.InsertRequestAsync(unit, request, plan, cancellationToken);
        await unit.AuditAsync(new AuditEntry("workflow.request.submit", "approval_request", request.Id.ToString(),
            new { request.DocumentType, request.DocumentId, amount = ApprovalRules.AmountText(amount), route = route.RouteId, route.Version }), cancellationToken);
        await unit.EnqueueAsync(new ApprovalRequestedV1(request.Id, request.DocumentType, request.DocumentId, request.UnitId, ApprovalRules.AmountText(amount)),
            "workflow.request.submit:" + request.Id, cancellationToken);
        var pending = plan.First(p => p.Status == StepStatus.Pending);
        return new ApprovalStarted(request.Id, "pending", pending.Step.No, pending.Step.Name);
    }

    public Task<CommandResult> DecideAsync(ICommandContext context, Guid requestId, Decide command, string idempotencyKey, CancellationToken cancellationToken)
    {
        const string operation = "workflow.request.decide";
        return IdempotentCommand.RunAsync(units, context, idempotencyKey, operation, RequestFingerprint.Of(new { requestId, command }), async unit =>
        {
            var actor = Actors.UserId(context.Actor)
                ?? throw new AccessDeniedException("access.denied", "يقرر في الاعتماد مستخدمٌ داخل باسمه.");
            var approve = command.Decision switch
            {
                "approve" => true,
                "reject" => false,
                _ => throw new DomainException("workflow.decision_invalid", "القرار «اعتماد» (approve) أو «رفض» (reject)."),
            };
            var request = await store.RequestForUpdateAsync(unit, requestId, cancellationToken)
                ?? throw new NotFoundException("workflow.request_unknown", "الطلب غير موجود في وحداتك.");
            if (request.Status != "pending")
            {
                throw new DomainException("workflow.not_pending", $"هذا الطلب {WorkflowNames.RequestStatus(request.Status)} من قبل، فلا قرار فيه.");
            }

            var plan = await store.PlanAsync(unit, request.Id, cancellationToken);
            var pending = plan.Single(p => p.Status == StepStatus.Pending);
            if (command.Step is { } seen && seen != pending.Step.No)
            {
                throw new DomainException("workflow.step_moved", $"تقدّم الطلب منذ فتحته؛ الخطوة الآن «{pending.Step.Name}». حدّث الصفحة.");
            }

            ApprovalRules.EnsureSeparateDuties(actor, request.RequestedBy, plan);
            await access.DemandAsync(unit, context, WorkflowPermissions.TasksDecide, request.UnitId, cancellationToken);
            if (!await roles.HoldsRoleAsync(unit, actor, pending.Step.RoleCode, request.UnitId, cancellationToken))
            {
                var role = await roles.RoleAsync(unit, pending.Step.RoleCode, cancellationToken);
                throw new AccessDeniedException("workflow.not_your_step", $"الخطوة «{pending.Step.Name}» يقررها من يحمل دور «{role?.Name ?? pending.Step.RoleCode}» في وحدة الطلب أو فوقها.");
            }

            var comment = ApprovalRules.Comment(command.Comment, required: !approve);
            var now = Clock.Now(clock);
            await store.UpdateStepAsync(unit, request.Id, pending.Step.No, approve ? StepStatus.Approved : StepStatus.Rejected, actor, now, comment, cancellationToken);
            string? outcome = null;
            if (approve && ApprovalRules.Next(plan, pending.Step.No) is { } next)
            {
                await store.UpdateStepAsync(unit, request.Id, next.Step.No, StepStatus.Pending, null, null, string.Empty, cancellationToken);
            }
            else
            {
                outcome = approve ? "approved" : "rejected";
                await EndAsync(unit, request, plan, pending.Step.No, outcome, now, cancellationToken);
            }

            await unit.AuditAsync(new AuditEntry(operation, "approval_request", request.Id.ToString(),
                new { step = pending.Step.No, decision = command.Decision, comment, outcome }), cancellationToken);
            await unit.EnqueueAsync(new ApprovalStepDecidedV1(request.Id, pending.Step.No, command.Decision!), $"{operation}:{request.Id}:{pending.Step.No}", cancellationToken);
            var view = await views.RequestAsync(unit, context, request.Id, cancellationToken);
            return new StoredResponse(200, JsonSerializer.Serialize(view, Json));
        }, cancellationToken);
    }

    /// <summary>The request ends: the steps not reached say so, and the owning module hears the outcome.</summary>
    internal async Task EndAsync(IUnitOfWork unit, RequestRow request, IReadOnlyList<PlannedStep> plan, int? decidedStep, string outcome, DateTime now, CancellationToken cancellationToken)
    {
        foreach (var open in plan.Where(p => p.Step.No != decidedStep && p.Status is StepStatus.Waiting or StepStatus.Pending))
        {
            await store.UpdateStepAsync(unit, request.Id, open.Step.No, StepStatus.NotReached, null, null, string.Empty, cancellationToken);
        }

        await store.CloseRequestAsync(unit, request.Id, outcome, now, cancellationToken);
        await unit.EnqueueAsync(new ApprovalDecidedV1(request.Id, request.DocumentType, request.DocumentId, outcome), "workflow.request.decided:" + request.Id, cancellationToken);
    }
}

/// <summary>The general approval request: written and sent in one transaction; only its author withdraws it.</summary>
public sealed class GeneralRequestCommands(IUnitOfWorkFactory units, IWorkflowStore store, IAccessGuard access, ApprovalEngine engine, WorkflowViews views, TimeProvider clock)
{
    public const string DocumentType = "workflow.general_request";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public Task<CommandResult> CreateAsync(ICommandContext context, NewGeneralRequest command, string idempotencyKey, CancellationToken cancellationToken)
    {
        const string operation = "workflow.general_request.create";
        return IdempotentCommand.RunAsync(units, context, idempotencyKey, operation, RequestFingerprint.Of(command), async unit =>
        {
            var author = Actors.UserId(context.Actor)
                ?? throw new AccessDeniedException("access.denied", "يقدّم الطلب مستخدمٌ داخل باسمه.");
            if (command.UnitId is not { } unitId || !await store.ActiveUnitAsync(unit, unitId, cancellationToken))
            {
                throw new NotFoundException("workflow.unit_unknown", "اختر وحدة قائمة من هيكل الشركة يُقدَّم فيها الطلب.");
            }

            await access.DemandAsync(unit, context, WorkflowPermissions.RequestsCreate, unitId, cancellationToken);
            var subject = (command.Subject ?? string.Empty).Trim();
            if (subject.Length is 0 or > 120)
            {
                throw new DomainException("workflow.subject_invalid", "اكتب موضوع الطلب، حتى 120 حرفًا.");
            }

            var details = (command.Details ?? string.Empty).Trim();
            if (details.Length > 2000)
            {
                throw new DomainException("workflow.details_too_long", "التفاصيل حتى 2000 حرف.");
            }

            var amount = ApprovalRules.Amount(string.IsNullOrWhiteSpace(command.Amount) ? "0" : command.Amount, "المبلغ");
            var row = new GeneralRequestRow(Guid.NewGuid(), unitId, subject, details, amount, author, Clock.Now(clock));
            await store.InsertGeneralRequestAsync(unit, row, cancellationToken);
            await unit.AuditAsync(new AuditEntry(operation, "general_request", row.Id.ToString(), new { unitId, subject, amount = ApprovalRules.AmountText(amount) }), cancellationToken);
            await engine.SubmitAsync(unit, context, new ApprovalSubmission(DocumentType, row.Id, subject, unitId, ApprovalRules.AmountText(amount)), cancellationToken);
            return new StoredResponse(201, JsonSerializer.Serialize(await views.GeneralRequestAsync(unit, context, row.Id, cancellationToken), Json));
        }, cancellationToken);
    }

    /// <summary>The author withdraws a request still waiting; the decisions already made stay on record.</summary>
    public Task<CommandResult> WithdrawAsync(ICommandContext context, Guid id, Withdraw command, string idempotencyKey, CancellationToken cancellationToken)
    {
        const string operation = "workflow.general_request.withdraw";
        return IdempotentCommand.RunAsync(units, context, idempotencyKey, operation, RequestFingerprint.Of(new { id, command }), async unit =>
        {
            var row = await store.GeneralRequestAsync(unit, id, cancellationToken)
                ?? throw new NotFoundException("workflow.request_unknown", "الطلب غير موجود في وحداتك.");
            if (Actors.UserId(context.Actor) != row.CreatedBy)
            {
                throw new AccessDeniedException("workflow.not_your_request", "يسحب الطلب من قدّمه وحده.");
            }

            var reason = ApprovalRules.Comment(command.Reason, required: false);
            var request = await store.OpenRequestForUpdateAsync(unit, DocumentType, id, cancellationToken)
                ?? throw new DomainException("workflow.not_pending", "قُرِّر هذا الطلب من قبل، فلا يُسحب.");
            var plan = await store.PlanAsync(unit, request.Id, cancellationToken);
            await engine.EndAsync(unit, request, plan, null, "cancelled", Clock.Now(clock), cancellationToken);
            await unit.AuditAsync(new AuditEntry(operation, "approval_request", request.Id.ToString(), new { reason }), cancellationToken);
            return new StoredResponse(200, JsonSerializer.Serialize(await views.GeneralRequestAsync(unit, context, id, cancellationToken), Json));
        }, cancellationToken);
    }
}

internal static class Clock
{
    /// <summary>UTC now at PostgreSQL's microsecond precision, so what is written reads back equal.</summary>
    public static DateTime Now(TimeProvider clock)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        return new DateTime(now.Ticks - (now.Ticks % 10), DateTimeKind.Utc);
    }
}
