using Estr.Contracts.Abstractions;
using System.Text.Json;
using Estr.Application;
using Estr.Kernel;
using Estr.Platform.Organization.Contracts;
using Estr.Platform.Organization.Domain;

namespace Estr.Platform.Organization.Application;

public sealed record CreateLegalEntity(
    string? Code, string? Name, string? NameEn, string? VatNumber, string? CrNumber,
    string? Street, string? BuildingNumber, string? AdditionalNumber, string? District, string? City, string? PostalCode);

public sealed record CreateOrgUnit(string? Code, string? Name, string? Kind, Guid? ParentId, Guid? LegalEntityId, string? FunctionCode);

public sealed record MoveOrgUnit(Guid? NewParentId);

/// <summary>Null clears the unit's own legal entity, so it inherits from its parent again.</summary>
public sealed record SetUnitLegalEntity(Guid? LegalEntityId);

public sealed record LegalEntityView(Guid Id, string Code, string Name, string? NameEn, string? VatNumber, string? CrNumber, NationalAddress? Address, string Status)
{
    public static LegalEntityView From(LegalEntity e) => new(e.Id, e.Code, e.Name, e.NameEn, e.VatNumber, e.CrNumber, e.Address, e.Status);
}

public sealed record OrgUnitView(Guid Id, string Code, string Name, string Kind, Guid? ParentId, Guid? LegalEntityId, string? FunctionCode, string Status, long AuditSeq)
{
    public static OrgUnitView From(OrgUnit u, long auditSeq) =>
        new(u.Id, u.Code, u.Name, OrgUnitKinds.Code(u.Kind), u.ParentId, u.LegalEntityId, u.FunctionCode, u.Status, auditSeq);
}

/// <summary>
/// Structure changes. Each one is a single transaction holding the change, its audit line, its outbox event and its
/// idempotency answer, under the tenant's tree lock (BR-ORG05). Each demands its permission over the exact units it
/// touches (slice 10): the parent for a new unit, both ends of a move.
/// </summary>
public sealed class OrganizationCommands(IUnitOfWorkFactory units, IOrganizationStore store, IAccessGuard access, TimeProvider clock)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public Task<CommandResult> CreateLegalEntityAsync(ICommandContext context, CreateLegalEntity command, string idempotencyKey, CancellationToken cancellationToken)
    {
        const string operation = "organization.legal_entity.create";
        return IdempotentCommand.RunAsync(units, context, idempotencyKey, operation, RequestFingerprint.Of(command), async unit =>
        {
            var now = Now();
            var entity = LegalEntityRules.Create(Guid.CreateVersion7(new DateTimeOffset(now)), command.Code, command.Name, command.NameEn, command.VatNumber,
                command.CrNumber, command.Street, command.BuildingNumber, command.AdditionalNumber, command.District, command.City, command.PostalCode);
            await access.DemandCompanyAsync(unit, context, OrganizationPermissions.LegalEntityManage, cancellationToken);
            await store.LockTreeAsync(unit, cancellationToken);
            if (await store.LegalEntityCodeTakenAsync(unit, entity.Code, cancellationToken))
            {
                throw new DomainException("organization.code_taken", $"الرمز {entity.Code} مستخدم لكيان قانوني آخر. اختر رمزًا آخر.");
            }

            await store.InsertLegalEntityAsync(unit, entity, now, context.Actor, cancellationToken);
            await unit.AuditAsync(new AuditEntry(operation, "legal_entity", entity.Id.ToString(), LegalEntityView.From(entity)), cancellationToken);
            await unit.EnqueueAsync(new LegalEntityCreatedV1(entity.Id, entity.Code, entity.Name, entity.VatNumber), $"{operation}:{idempotencyKey}", cancellationToken);
            return new StoredResponse(201, JsonSerializer.Serialize(LegalEntityView.From(entity), Json));
        }, cancellationToken);
    }

    public Task<CommandResult> CreateUnitAsync(ICommandContext context, CreateOrgUnit command, string idempotencyKey, CancellationToken cancellationToken)
    {
        const string operation = "organization.unit.create";
        return IdempotentCommand.RunAsync(units, context, idempotencyKey, operation, RequestFingerprint.Of(command), async unit =>
        {
            var kind = OrgUnitKinds.Parse(command.Kind);
            var code = OrgRules.Code(command.Code, "الوحدة");
            var name = OrgRules.Name(command.Name, "الوحدة");
            var function = OrgRules.Function(kind, command.FunctionCode);
            var parentId = command.ParentId ?? throw new DomainException("organization.parent_required", "حدّد الوحدة الأم. كل وحدة تقع تحت المركز الرئيسي أو تحت وحدة منه.");

            await store.LockTreeAsync(unit, cancellationToken);
            var parent = await ActiveUnitAsync(unit, parentId, "الوحدة الأم", cancellationToken);
            await access.DemandAsync(unit, context, OrganizationPermissions.StructureManage, parent.Id, cancellationToken);
            OrgRules.EnsureCanSitUnder(kind, parent.Kind);
            if (function is not null && await store.FindFunctionAsync(unit, function, cancellationToken) is null)
            {
                throw new DomainException("organization.function_unknown", "الوظيفة غير موجودة في قائمة الوظائف. اختر وظيفة من القائمة.");
            }

            if (command.LegalEntityId is { } le)
            {
                // Which company issues the invoices is a company-wide decision (review finding 4).
                await access.DemandCompanyAsync(unit, context, OrganizationPermissions.LegalEntityManage, cancellationToken);
                await ActiveLegalEntityAsync(unit, le, cancellationToken);
            }

            if (await store.UnitCodeTakenAsync(unit, code, cancellationToken))
            {
                throw new DomainException("organization.code_taken", $"الرمز {code} مستخدم لوحدة أخرى. اختر رمزًا آخر.");
            }

            var now = Now();
            var created = new OrgUnit(Guid.CreateVersion7(new DateTimeOffset(now)), code, name, kind, parent.Id, command.LegalEntityId, function, "active");
            await store.InsertUnitAsync(unit, created, now, context.Actor, cancellationToken);
            var seq = await unit.AuditAsync(new AuditEntry(operation, "org_unit", created.Id.ToString(), OrgUnitView.From(created, 0)), cancellationToken);
            await unit.EnqueueAsync(new OrgUnitCreatedV1(created.Id, created.Code, OrgUnitKinds.Code(kind), parent.Id, function), $"{operation}:{idempotencyKey}", cancellationToken);
            return new StoredResponse(201, JsonSerializer.Serialize(OrgUnitView.From(created, seq), Json));
        }, cancellationToken);
    }

    /// <summary>BR-ORG04: a unit moves with everything under it. This is how a directorate is added later: create it, move projects under it.</summary>
    public Task<CommandResult> MoveUnitAsync(ICommandContext context, Guid unitId, MoveOrgUnit command, string idempotencyKey, CancellationToken cancellationToken)
    {
        const string operation = "organization.unit.move";
        return IdempotentCommand.RunAsync(units, context, idempotencyKey, operation, RequestFingerprint.Of(new { unitId, command }), async unit =>
        {
            var toId = command.NewParentId ?? throw new DomainException("organization.parent_required", "حدّد الوحدة الأم الجديدة.");
            await store.LockTreeAsync(unit, cancellationToken);
            var moving = await ActiveUnitAsync(unit, unitId, "الوحدة", cancellationToken, fromRoute: true);
            var fromId = moving.ParentId ?? throw new DomainException("organization.root_fixed", "المركز الرئيسي جذر الشجرة ولا يُنقل.");
            if (fromId == toId)
            {
                throw new DomainException("organization.move_same_parent", "الوحدة تحت هذه الوحدة الأم أصلًا. اختر وحدة أمًّا أخرى.");
            }

            var target = await ActiveUnitAsync(unit, toId, "الوحدة الأم الجديدة", cancellationToken);
            // A move changes whose roles reach the unit, so both ends must agree: the old parent, the unit, the new parent
            // (review finding 1).
            await access.DemandAsync(unit, context, OrganizationPermissions.StructureManage, fromId, cancellationToken);
            await access.DemandAsync(unit, context, OrganizationPermissions.StructureManage, moving.Id, cancellationToken);
            await access.DemandAsync(unit, context, OrganizationPermissions.StructureManage, target.Id, cancellationToken);
            if (await store.IsInSubtreeAsync(unit, moving.Id, target.Id, cancellationToken))
            {
                throw new DomainException("organization.move_cycle", "لا تُنقل الوحدة تحت نفسها أو تحت وحدة من وحداتها. اختر وحدة أمًّا من خارج فرعها.");
            }

            OrgRules.EnsureCanSitUnder(moving.Kind, target.Kind);
            var now = Now();
            await store.MoveUnitAsync(unit, Guid.CreateVersion7(new DateTimeOffset(now)), moving.Id, fromId, target.Id, now, context.Actor, cancellationToken);
            var moved = moving with { ParentId = target.Id };
            var seq = await unit.AuditAsync(new AuditEntry(operation, "org_unit", moving.Id.ToString(), new { from = fromId, to = target.Id }), cancellationToken);
            await unit.EnqueueAsync(new OrgUnitMovedV1(moving.Id, fromId, target.Id), $"{operation}:{idempotencyKey}", cancellationToken);
            return new StoredResponse(200, JsonSerializer.Serialize(OrgUnitView.From(moved, seq), Json));
        }, cancellationToken);
    }

    /// <summary>BR-ORG06: a unit closes only when nothing under it is still active. The head office never closes.</summary>
    public Task<CommandResult> CloseUnitAsync(ICommandContext context, Guid unitId, string idempotencyKey, CancellationToken cancellationToken)
    {
        const string operation = "organization.unit.close";
        return IdempotentCommand.RunAsync(units, context, idempotencyKey, operation, RequestFingerprint.Of(new { unitId }), async unit =>
        {
            await store.LockTreeAsync(unit, cancellationToken);
            var closing = await ActiveUnitAsync(unit, unitId, "الوحدة", cancellationToken, fromRoute: true);
            await access.DemandAsync(unit, context, OrganizationPermissions.StructureManage, closing.Id, cancellationToken);
            if (closing.Kind == OrgUnitKind.HeadOffice)
            {
                throw new DomainException("organization.root_fixed", "المركز الرئيسي لا يُغلق.");
            }

            var children = await store.ActiveChildrenAsync(unit, closing.Id, cancellationToken);
            if (children > 0)
            {
                throw new DomainException("organization.close_has_children", $"تحت هذه الوحدة {children} وحدة نشطة. انقلها أو أغلقها أولًا.");
            }

            var now = Now();
            await store.CloseUnitAsync(unit, closing.Id, now, cancellationToken);
            var seq = await unit.AuditAsync(new AuditEntry(operation, "org_unit", closing.Id.ToString(), new { status = "closed" }), cancellationToken);
            await unit.EnqueueAsync(new OrgUnitClosedV1(closing.Id), $"{operation}:{idempotencyKey}", cancellationToken);
            return new StoredResponse(200, JsonSerializer.Serialize(OrgUnitView.From(closing with { Status = "closed" }, seq), Json));
        }, cancellationToken);
    }

    /// <summary>
    /// BR-ORG03: a unit acts for its own legal entity, or else for its nearest ancestor's. The head office must have one.
    /// Changing it needs the structure permission over the unit and the legal-entity permission over the company.
    /// </summary>
    public Task<CommandResult> SetLegalEntityAsync(ICommandContext context, Guid unitId, SetUnitLegalEntity command, string idempotencyKey, CancellationToken cancellationToken)
    {
        const string operation = "organization.unit.set_legal_entity";
        return IdempotentCommand.RunAsync(units, context, idempotencyKey, operation, RequestFingerprint.Of(new { unitId, command }), async unit =>
        {
            await store.LockTreeAsync(unit, cancellationToken);
            var target = await ActiveUnitAsync(unit, unitId, "الوحدة", cancellationToken, fromRoute: true);
            await access.DemandAsync(unit, context, OrganizationPermissions.StructureManage, target.Id, cancellationToken);
            await access.DemandCompanyAsync(unit, context, OrganizationPermissions.LegalEntityManage, cancellationToken);
            if (command.LegalEntityId is { } le)
            {
                await ActiveLegalEntityAsync(unit, le, cancellationToken);
            }
            else if (target.Kind == OrgUnitKind.HeadOffice)
            {
                throw new DomainException("organization.root_needs_legal_entity", "المركز الرئيسي يحتاج كيانًا قانونيًا تتبعه الوحدات. اختر كيانًا بدل الإزالة.");
            }

            await store.SetLegalEntityAsync(unit, target.Id, command.LegalEntityId, cancellationToken);
            var seq = await unit.AuditAsync(new AuditEntry(operation, "org_unit", target.Id.ToString(), new { from = target.LegalEntityId, to = command.LegalEntityId }), cancellationToken);
            await unit.EnqueueAsync(new OrgUnitLegalEntitySetV1(target.Id, command.LegalEntityId), $"{operation}:{idempotencyKey}", cancellationToken);
            return new StoredResponse(200, JsonSerializer.Serialize(OrgUnitView.From(target with { LegalEntityId = command.LegalEntityId }, seq), Json));
        }, cancellationToken);
    }

    /// <summary>A unit named in the URL that does not exist answers 404; one named in the body is a business refusal (422).</summary>
    private async Task<OrgUnit> ActiveUnitAsync(IUnitOfWork unit, Guid id, string what, CancellationToken cancellationToken, bool fromRoute = false)
    {
        var found = await store.FindUnitAsync(unit, id, cancellationToken);
        if (found is null)
        {
            var message = $"{what} غير موجودة في منشأتك. تأكد من اختيارها من الشجرة.";
            throw fromRoute ? new NotFoundException("organization.unit_not_found", message) : new DomainException("organization.unit_not_found", message);
        }

        if (!found.IsActive)
        {
            throw new DomainException("organization.unit_closed", $"{what} ({found.Code}) مغلقة. اختر وحدة نشطة.");
        }

        return found;
    }

    private async Task ActiveLegalEntityAsync(IUnitOfWork unit, Guid id, CancellationToken cancellationToken)
    {
        var found = await store.FindLegalEntityAsync(unit, id, cancellationToken)
            ?? throw new DomainException("organization.legal_entity_not_found", "الكيان القانوني غير موجود في منشأتك. اختره من قائمة الكيانات.");
        if (!found.IsActive)
        {
            throw new DomainException("organization.legal_entity_inactive", $"الكيان القانوني {found.Code} غير نشط. اختر كيانًا نشطًا.");
        }
    }

    private DateTime Now()
    {
        var now = clock.GetUtcNow().UtcDateTime;
        return new DateTime(now.Ticks - (now.Ticks % 10), DateTimeKind.Utc);
    }
}
