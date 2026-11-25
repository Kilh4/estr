using Estr.Contracts.Abstractions;
using System.Text.Json;
using Estr.Application;
using Estr.Kernel;
using Estr.Platform.Access.Contracts;
using Estr.Platform.Workflow.Contracts;
using Estr.Platform.Workflow.Domain;

namespace Estr.Platform.Workflow.Application;

/// <summary><c>OwnerUsername</c>: who receives the route's exceptions; the definer when empty.</summary>
public sealed record DefineRoute(string? DocumentType, Guid? ScopeUnitId, string? Name, IReadOnlyList<StepInput>? Steps, DateTimeOffset? EffectiveFrom, string? OwnerUsername = null);

/// <summary><c>Action</c>: "approver_available" (someone may decide now) or "withdraw_request".</summary>
public sealed record CloseItem(string? Action, string? Note);

public sealed record ReviseRoute(IReadOnlyList<StepInput>? Steps, DateTimeOffset? EffectiveFrom, string? Note);

/// <summary>
/// <c>Decision</c>: "approve", "approve_partial" (with <c>ApprovedAmount</c>), "reject", or "return" (to the requester for an
/// answer). Reject, partial and return need a comment.
/// </summary>
public sealed record Decide(string? Decision, string? Comment, int? Step, string? ApprovedAmount = null);

public sealed record Respond(string? Text);

public sealed record NewGeneralRequest(Guid? UnitId, string? Subject, string? Details, string? Amount);

public sealed record Withdraw(string? Reason);

/// <summary>Defining routes (BR-WF01, BR-WF02, BR-WF07). Company-wide permission; every change is a new dated version.</summary>
public sealed class RouteCommands(IUnitOfWorkFactory units, IWorkflowStore store, IAccessGuard access, IRoleDirectory roles, Estr.Platform.Identity.Contracts.IUserDirectory users, WorkflowViews views, TimeProvider clock)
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

            Guid? owner = Actors.UserId(context.Actor);
            if (!string.IsNullOrWhiteSpace(command.OwnerUsername))
            {
                var user = await users.FindByUsernameAsync(unit, command.OwnerUsername, cancellationToken);
                owner = user is { IsActive: true } ? user.Id
                    : throw new DomainException("workflow.owner_unknown", "مالك المسار مستخدم نشط في المنشأة، يتسلم ما يتعطل في المسار.");
            }

            var now = Now();
            var route = new RouteRow(Guid.NewGuid(), type, scope, name, now, context.Actor, owner);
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

            if (note.Length == 0)
            {
                throw new DomainException("workflow.revision_reason_required", "اكتب سبب تعديل مسار الاعتماد قبل حفظ النسخة.");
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

    private DateTimeOffset Now() => Clock.Now(clock);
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
        await EnsureApproverAsync(unit, request, plan, pending, route.OwnerUserId, now, cancellationToken);
        return new ApprovalStarted(request.Id, "pending", pending.Step.No, pending.Step.Name);
    }

    public Task<CommandResult> DecideAsync(ICommandContext context, Guid requestId, Decide command, string idempotencyKey, CancellationToken cancellationToken)
    {
        const string operation = "workflow.request.decide";
        return IdempotentCommand.RunAsync(units, context, idempotencyKey, operation, RequestFingerprint.Of(new { requestId, command }), async unit =>
        {
            var actor = Actors.UserId(context.Actor)
                ?? throw new AccessDeniedException("access.denied", "يقرر في الاعتماد مستخدمٌ داخل باسمه.");
            var decision = command.Decision is "approve" or "approve_partial" or "reject" or "return" ? command.Decision
                : throw new DomainException("workflow.decision_invalid", "القرار «اعتماد» (approve) أو «اعتماد جزئي» (approve_partial) أو «رفض» (reject) أو «إرجاع للاستيضاح» (return).");
            var approve = decision is "approve" or "approve_partial";
            var request = await store.RequestForUpdateAsync(unit, requestId, cancellationToken)
                ?? throw new NotFoundException("workflow.request_unknown", "الطلب غير موجود في وحداتك.");
            if (request.Status == "returned")
            {
                throw new DomainException("workflow.awaiting_response", "الطلب مُرجَع لصاحبه وينتظر رده، فلا قرار فيه حتى يرد.");
            }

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

            var comment = ApprovalRules.Comment(command.Comment, required: decision != "approve");
            var now = Clock.Now(clock);
            if (decision == "return")
            {
                // BR-WF15: back to the requester with a reason; the step keeps waiting for the same deciders.
                await store.AddNoteAsync(unit, request.Id, pending.Step.No, "return", actor, now, comment, cancellationToken);
                await store.SetOpenStatusAsync(unit, request.Id, "returned", cancellationToken);
                await unit.AuditAsync(new AuditEntry(operation, "approval_request", request.Id.ToString(), new { step = pending.Step.No, decision, comment }), cancellationToken);
                await unit.EnqueueAsync(new ApprovalReturnedV1(request.Id, pending.Step.No, request.RequestedBy), $"{operation}:{request.Id}:{pending.Step.No}:return:{now.UtcTicks}", cancellationToken);
                return new StoredResponse(200, JsonSerializer.Serialize(await views.RequestAsync(unit, context, request.Id, cancellationToken), Json));
            }

            var soFar = ApprovalRules.ApprovedSoFar(plan, request.Amount);
            var approved = decision == "approve_partial" ? ApprovalRules.PartialAmount(command.ApprovedAmount, soFar) : soFar;
            await store.UpdateStepAsync(unit, request.Id, pending.Step.No, approve ? StepStatus.Approved : StepStatus.Rejected, actor, now, comment,
                approve ? approved : null, cancellationToken);
            string? outcome = null;
            foreach (var item in (await store.OpenExceptionsForAsync(unit, request.Id, cancellationToken)).Where(e => e.StepNo == pending.Step.No))
            {
                await store.ResolveExceptionAsync(unit, item.Id, now, "system:workflow", "قُرِّرت الخطوة.", cancellationToken);
            }

            if (approve && ApprovalRules.Next(plan, pending.Step.No) is { } next)
            {
                await store.UpdateStepAsync(unit, request.Id, next.Step.No, StepStatus.Pending, null, null, string.Empty, cancellationToken);
                var after = plan.Select(p => p.Step.No == pending.Step.No ? p with { Status = StepStatus.Approved, ActedBy = actor, ActedAt = now, ApprovedAmount = approved }
                    : p.Step.No == next.Step.No ? p with { Status = StepStatus.Pending } : p).ToList();
                var owner = (await store.RouteAsync(unit, request.RouteId, cancellationToken))?.OwnerUserId;
                await EnsureApproverAsync(unit, request, after, after.Single(p => p.Step.No == next.Step.No), owner, now, cancellationToken);
            }
            else
            {
                outcome = approve ? ApprovalRules.ApprovedOutcome(approved, request.Amount) : "rejected";
                await EndAsync(unit, request, plan, pending.Step.No, outcome, now, approve ? approved : null, cancellationToken);
            }

            await unit.AuditAsync(new AuditEntry(operation, "approval_request", request.Id.ToString(),
                new { step = pending.Step.No, decision, comment, approved = approve ? ApprovalRules.AmountText(approved) : null, outcome }), cancellationToken);
            await unit.EnqueueAsync(new ApprovalStepDecidedV1(request.Id, pending.Step.No, decision), $"{operation}:{request.Id}:{pending.Step.No}", cancellationToken);
            var view = await views.RequestAsync(unit, context, request.Id, cancellationToken);
            return new StoredResponse(200, JsonSerializer.Serialize(view, Json));
        }, cancellationToken);
    }

    public async Task RespondAsync(IUnitOfWork unit, ICommandContext context, string documentType, Guid documentId, string? text, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var actor = Actors.UserId(context.Actor)
            ?? throw new AccessDeniedException("access.denied", "يرد صاحب الطلب باسمه.");
        var request = await store.OpenRequestForUpdateAsync(unit, documentType, documentId, cancellationToken);
        if (request is not { Status: "returned" })
        {
            throw new DomainException("workflow.not_returned", "الطلب ليس مُرجَعًا للرد.");
        }

        if (request.RequestedBy != actor)
        {
            throw new AccessDeniedException("workflow.not_your_request", "يرد على الإرجاع صاحب الطلب وحده.");
        }

        var answer = (text ?? string.Empty).Trim();
        if (answer.Length is 0 or > 1000)
        {
            throw new DomainException("workflow.response_required", "اكتب ردك على سبب الإرجاع، حتى 1000 حرف.");
        }

        var plan = await store.PlanAsync(unit, request.Id, cancellationToken);
        var pending = plan.Single(p => p.Status == StepStatus.Pending);
        var now = Clock.Now(clock);
        await store.AddNoteAsync(unit, request.Id, pending.Step.No, "response", actor, now, answer, cancellationToken);
        await store.SetOpenStatusAsync(unit, request.Id, "pending", cancellationToken);
        var route = await store.RouteAsync(unit, request.RouteId, cancellationToken);
        await EnsureApproverAsync(unit, request, plan, pending, route?.OwnerUserId, now, cancellationToken);
        await unit.AuditAsync(new AuditEntry("workflow.request.respond", "approval_request", request.Id.ToString(), new { step = pending.Step.No, answer }), cancellationToken);
        await unit.EnqueueAsync(new ApprovalRespondedV1(request.Id, pending.Step.No), $"workflow.request.respond:{request.Id}:{now.UtcTicks}", cancellationToken);
    }

    /// <summary>
    /// BR-WF11 (constitution 17): a step nobody may decide does not wait in silence. It becomes an exception item for the
    /// route's owner, due in two days, that names the role and what to do.
    /// </summary>
    internal async Task EnsureApproverAsync(IUnitOfWork unit, RequestRow request, IReadOnlyList<PlannedStep> plan, PlannedStep pending, Guid? owner, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if ((await views.EligibleAsync(unit, request, plan, pending, cancellationToken)).Count > 0
            || await store.HasOpenExceptionAsync(unit, ApprovalRules.NoApproverKind, request.Id, pending.Step.No, cancellationToken))
        {
            return;
        }

        var role = await roles.RoleAsync(unit, pending.Step.RoleCode, cancellationToken);
        var item = new ExceptionRow(Guid.NewGuid(), ApprovalRules.NoApproverKind, "approval_request", request.Id, pending.Step.No,
            $"لا يوجد معتمد لخطوة «{pending.Step.Name}»",
            $"الطلب «{request.DocumentRef}» يحتاج دور «{role?.Name ?? pending.Step.RoleCode}» على وحدة الطلب أو فوقها. أسنِد الدور لشخص مؤهل ثم أغلق البند، أو اسحب الطلب.",
            owner, now.Add(ApprovalRules.ExceptionDue), "open", now, null, null, null);
        await store.InsertExceptionAsync(unit, item, cancellationToken);
        await unit.AuditAsync(new AuditEntry("workflow.exception.raise", "exception_item", item.Id.ToString(), new { item.Kind, request = request.Id, step = pending.Step.No, owner }), cancellationToken);
        await unit.EnqueueAsync(new ExceptionRaisedV1(item.Id, item.Kind, request.Id, owner, item.DueAt), "workflow.exception.raise:" + item.Id, cancellationToken);
    }

    /// <summary>The request ends: the steps not reached say so, and the owning module hears the outcome.</summary>
    internal Task EndAsync(IUnitOfWork unit, RequestRow request, IReadOnlyList<PlannedStep> plan, int? decidedStep, string outcome, DateTimeOffset now, CancellationToken cancellationToken) =>
        EndAsync(unit, request, plan, decidedStep, outcome, now, null, cancellationToken);

    internal async Task EndAsync(IUnitOfWork unit, RequestRow request, IReadOnlyList<PlannedStep> plan, int? decidedStep, string outcome, DateTimeOffset now, Money? approvedAmount, CancellationToken cancellationToken)
    {
        foreach (var open in plan.Where(p => p.Step.No != decidedStep && p.Status is StepStatus.Waiting or StepStatus.Pending))
        {
            await store.UpdateStepAsync(unit, request.Id, open.Step.No, StepStatus.NotReached, null, null, string.Empty, cancellationToken);
        }

        await store.CloseRequestAsync(unit, request.Id, outcome, now, approvedAmount, cancellationToken);
        foreach (var item in await store.OpenExceptionsForAsync(unit, request.Id, cancellationToken))
        {
            await store.ResolveExceptionAsync(unit, item.Id, now, "system:workflow", $"انتهى الطلب: {WorkflowNames.RequestStatus(outcome)}.", cancellationToken);
        }

        await unit.EnqueueAsync(new ApprovalDecidedV2(request.Id, request.DocumentType, request.DocumentId, outcome, approvedAmount is { } a ? ApprovalRules.AmountText(a) : null),
            "workflow.request.decided:" + request.Id, cancellationToken);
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

    /// <summary>BR-WF15: the author answers a return; the request waits at the same step again.</summary>
    public Task<CommandResult> RespondAsync(ICommandContext context, Guid id, Respond command, string idempotencyKey, CancellationToken cancellationToken)
    {
        const string operation = "workflow.general_request.respond";
        return IdempotentCommand.RunAsync(units, context, idempotencyKey, operation, RequestFingerprint.Of(new { id, command }), async unit =>
        {
            _ = await store.GeneralRequestAsync(unit, id, cancellationToken)
                ?? throw new NotFoundException("workflow.request_unknown", "الطلب غير موجود في وحداتك.");
            await engine.RespondAsync(unit, context, DocumentType, id, command.Text, cancellationToken);
            return new StoredResponse(200, JsonSerializer.Serialize(await views.GeneralRequestAsync(unit, context, id, cancellationToken), Json));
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
            // A returned request may be withdrawn too: its requester decided not to answer.
            var plan = await store.PlanAsync(unit, request.Id, cancellationToken);
            await engine.EndAsync(unit, request, plan, null, "cancelled", Clock.Now(clock), cancellationToken);
            await unit.AuditAsync(new AuditEntry(operation, "approval_request", request.Id.ToString(), new { reason }), cancellationToken);
            return new StoredResponse(200, JsonSerializer.Serialize(await views.GeneralRequestAsync(unit, context, id, cancellationToken), Json));
        }, cancellationToken);
    }
}

/// <summary>Closing exception items (BR-WF12): with a stated resolution, and only when the cause is really gone.</summary>
public sealed class ExceptionCommands(IUnitOfWorkFactory units, IWorkflowStore store, IAccessGuard access, ApprovalEngine engine, WorkflowViews views, TimeProvider clock)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public Task<CommandResult> ResolveAsync(ICommandContext context, Guid id, CloseItem command, string idempotencyKey, CancellationToken cancellationToken)
    {
        const string operation = "workflow.exception.resolve";
        return IdempotentCommand.RunAsync(units, context, idempotencyKey, operation, RequestFingerprint.Of(new { id, command }), async unit =>
        {
            await access.DemandCompanyAsync(unit, context, WorkflowPermissions.RoutesManage, cancellationToken);
            var item = await store.ExceptionAsync(unit, id, cancellationToken)
                ?? throw new NotFoundException("workflow.exception_unknown", "البند غير موجود.");
            // Decisions, withdrawals and manual resolution all serialize on the request before updating its items.
            var request = await store.RequestForUpdateAsync(unit, item.SubjectId, cancellationToken)
                ?? throw new NotFoundException("workflow.request_unknown", "طلب هذا البند غير ظاهر لك؛ تحتاج الاطلاع على طلبات وحدته.");
            item = await store.ExceptionAsync(unit, id, cancellationToken)
                ?? throw new NotFoundException("workflow.exception_unknown", "البند غير موجود.");
            if (item.Status != "open")
            {
                throw new DomainException("workflow.exception_closed", "أُغلق هذا البند من قبل.");
            }

            var note = ApprovalRules.Comment(command.Note, required: false);
            if (note.Length == 0)
            {
                throw new DomainException("workflow.resolution_required", "اكتب ما فُعل لإغلاق البند، فهو سجل لمن يأتي بعدك.");
            }

            var now = Clock.Now(clock);
            var plan = await store.PlanAsync(unit, request.Id, cancellationToken);
            switch (command.Action)
            {
                case "approver_available":
                    var pending = plan.FirstOrDefault(p => p.Status == StepStatus.Pending);
                    if (request.Status is "pending" or "returned" && pending is not null && (await views.EligibleAsync(unit, request, plan, pending, cancellationToken)).Count == 0)
                    {
                        throw new DomainException("workflow.still_no_approver", $"ما زال لا أحد يستطيع قرار «{pending.Step.Name}». أسنِد دور الخطوة لشخص غير صاحب الطلب أولًا، أو اسحب الطلب.");
                    }

                    await store.ResolveExceptionAsync(unit, item.Id, now, context.Actor, note, cancellationToken);
                    break;
                case "withdraw_request":
                    await store.ResolveExceptionAsync(unit, item.Id, now, context.Actor, note, cancellationToken);
                    if (request.Status is "pending" or "returned")
                    {
                        await engine.EndAsync(unit, request, plan, null, "cancelled", now, cancellationToken);
                    }

                    break;
                default:
                    throw new DomainException("workflow.resolution_action", "الإغلاق «صار هناك من يقرر» (approver_available) أو «سحب الطلب» (withdraw_request).");
            }

            await unit.AuditAsync(new AuditEntry(operation, "exception_item", item.Id.ToString(), new { command.Action, note, request = request.Id }), cancellationToken);
            return new StoredResponse(200, JsonSerializer.Serialize(await views.ExceptionAsync(unit, item.Id, cancellationToken), Json));
        }, cancellationToken);
    }
}

internal static class Clock
{
    /// <summary>UTC now at PostgreSQL's microsecond precision, so what is written reads back equal.</summary>
    public static DateTimeOffset Now(TimeProvider clock)
    {
        var now = clock.GetUtcNow();
        return new DateTimeOffset(now.UtcTicks - (now.UtcTicks % 10), TimeSpan.Zero);
    }
}
