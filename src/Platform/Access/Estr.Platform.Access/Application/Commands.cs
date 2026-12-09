using Estr.Contracts.Abstractions;
using System.Text.Json;
using Estr.Application;
using Estr.Kernel;
using Estr.Platform.Access.Contracts;
using Estr.Platform.Access.Domain;
using Estr.Platform.Identity.Contracts;

namespace Estr.Platform.Access.Application;

public sealed record GrantRole(string? Username, string? RoleCode, Guid? UnitId, DateTimeOffset? ValidTo);

public sealed record CreateRole(string? Code, string? Name, string? Description, IReadOnlyList<string>? Permissions);

public sealed record AssignmentView(
    Guid Id, Guid UserId, string Username, string DisplayName, string RoleCode, string RoleName, Guid UnitId, string UnitCode, string UnitName,
    DateTime ValidFrom, DateTime? ValidTo, DateTime GrantedAt, string GrantedBy, DateTime? RevokedAt, string? RevokedBy, bool Live, long AuditSeq)
{
    public static AssignmentView From(AssignmentRow r, DateTime now, long auditSeq = 0) => new(
        r.Assignment.Id, r.Assignment.UserId, r.Username, r.DisplayName, r.Assignment.RoleCode, r.RoleName, r.Assignment.UnitId, r.UnitCode, r.UnitName,
        r.Assignment.ValidFrom, r.Assignment.ValidTo, r.Assignment.GrantedAt, r.Assignment.GrantedBy, r.Assignment.RevokedAt, r.Assignment.RevokedBy,
        r.Assignment.IsLive(now), auditSeq);
}

/// <summary>
/// Granting, revoking and defining roles. A user acts only within what they hold (BR-ACC01 … BR-ACC08); a system actor
/// (the migrator's bootstrap) is checked by the caller instead. Every change is one transaction with its audit line,
/// its outbox event and its idempotency answer, under the tenant's access lock.
/// </summary>
public sealed class AccessCommands(IUnitOfWorkFactory units, IAccessStore store, IUserDirectory users, TimeProvider clock)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public Task<CommandResult> GrantAsync(ICommandContext context, GrantRole command, string idempotencyKey, CancellationToken cancellationToken)
    {
        const string operation = "access.role.grant";
        return IdempotentCommand.RunAsync(units, context, idempotencyKey, operation, RequestFingerprint.Of(command), async unit =>
        {
            var now = Now();
            var validTo = AccessRules.ValidTo(command.ValidTo, now);
            var roleCode = AccessRules.RoleCode(command.RoleCode);
            var unitId = command.UnitId ?? throw new DomainException("access.unit_required", "حدّد الوحدة التي يسري فيها الدور.");
            await store.LockAsync(unit, cancellationToken);

            // Roles and units are visible to every signed-in user; who may grant here is settled before anything about
            // the grantee is looked up, so "no such user" is told only to someone allowed to grant here (finding 8).
            var role = await store.RoleAsync(unit, roleCode, cancellationToken)
                ?? throw new DomainException("access.role_not_found", "الدور غير موجود. اختره من قائمة الأدوار.");
            var place = await ActiveUnitAsync(unit, unitId, cancellationToken);
            var actor = Actors.UserId(context.Actor);
            if (actor is { } grantor)
            {
                await WithinWhatTheyHoldAsync(unit, grantor, role, place, "تمنح", now, cancellationToken);
                EndsWithTheGrantor(validTo, await store.HoldEndsAsync(unit, grantor, Permissions.GrantsManage, place.Id, now, cancellationToken));
            }
            else if (!Actors.IsSystem(context.Actor))
            {
                throw new AccessDeniedException("access.denied", "لا يُعرف من يطلب هذا. سجّل الدخول.");
            }

            var user = await users.FindByUsernameAsync(unit, command.Username ?? string.Empty, cancellationToken);
            if (user is not { IsActive: true })
            {
                throw new DomainException("access.user_not_found", "لا يوجد مستخدم نشط بهذا الاسم في المنشأة.");
            }

            if (actor == user.Id)
            {
                throw new AccessDeniedException("access.self_grant", "لا يمنح أحد نفسه دورًا. اطلبه ممن يدير الصلاحيات في هذه الوحدة.");
            }

            await CompanyRolesStayAtHeadOfficeAsync(unit, role, place, cancellationToken);

            if (await store.LiveAssignmentExistsAsync(unit, user.Id, role.Code, place.Id, now, cancellationToken))
            {
                throw new DomainException("access.already_granted", $"{user.DisplayName} يملك دور «{role.Name}» في {place.Code} أصلًا.");
            }

            var assignment = new Assignment(Guid.CreateVersion7(new DateTimeOffset(now)), user.Id, role.Code, place.Id, now, validTo, now, context.Actor, null, null);
            await store.InsertAssignmentAsync(unit, assignment, cancellationToken);
            var seq = await unit.AuditAsync(new AuditEntry(operation, "role_assignment", assignment.Id.ToString(), new { user = user.Id, role = role.Code, unit = place.Id, validTo }), cancellationToken);
            await unit.EnqueueAsync(new RoleGrantedV1(assignment.Id, user.Id, role.Code, place.Id, validTo), $"{operation}:{idempotencyKey}", cancellationToken);
            var view = AssignmentView.From(new AssignmentRow(assignment, user.Username, user.DisplayName, role.Name, place.Code, place.Name), now, seq);
            return new StoredResponse(201, JsonSerializer.Serialize(view, Json));
        }, cancellationToken);
    }

    public Task<CommandResult> RevokeAsync(ICommandContext context, Guid assignmentId, string idempotencyKey, CancellationToken cancellationToken)
    {
        const string operation = "access.role.revoke";
        return IdempotentCommand.RunAsync(units, context, idempotencyKey, operation, RequestFingerprint.Of(new { assignmentId }), async unit =>
        {
            var now = Now();
            await store.LockAsync(unit, cancellationToken);
            // Not there, another tenant's, or outside the caller's place: the same 404 (finding 8).
            var notFound = new NotFoundException("access.assignment_not_found", "الإسناد غير موجود في وحداتك.");
            var assignment = await store.AssignmentAsync(unit, assignmentId, cancellationToken) ?? throw notFound;
            var role = await store.RoleAsync(unit, assignment.RoleCode, cancellationToken)
                ?? throw new InvalidOperationException("An assignment's role always exists (foreign key).");
            var place = await store.UnitAsync(unit, assignment.UnitId, cancellationToken)
                ?? throw new InvalidOperationException("An assignment's unit always exists (foreign key).");
            if (Actors.UserId(context.Actor) is { } actor)
            {
                if (!await store.HoldsOverUnitAsync(unit, actor, Permissions.GrantsManage, place.Id, now, cancellationToken))
                {
                    throw notFound;
                }

                await WithinWhatTheyHoldAsync(unit, actor, role, place, "تسحب", now, cancellationToken);
            }
            else if (!Actors.IsSystem(context.Actor))
            {
                throw new AccessDeniedException("access.denied", "لا يُعرف من يطلب هذا. سجّل الدخول.");
            }

            if (assignment.RevokedAt is not null)
            {
                throw new DomainException("access.already_revoked", "هذا الإسناد مسحوب من قبل.");
            }

            // Only a permanent administrator keeps the company managed: a temporary one ends by itself (finding 3).
            if (role.Code == AccessRules.SystemAdministrator && place.IsHeadOffice && assignment.IsLive(now) && assignment.ValidTo is null
                && await store.LiveAdministratorsAsync(unit, now, cancellationToken) <= 1)
            {
                throw new DomainException("access.last_administrator", "هذا آخر مسؤول نظام للمنشأة. أسند الدور لشخص آخر في المركز الرئيسي أولًا، ثم اسحبه.");
            }

            await store.RevokeAsync(unit, assignment.Id, now, context.Actor, cancellationToken);
            var seq = await unit.AuditAsync(new AuditEntry(operation, "role_assignment", assignment.Id.ToString(), new { user = assignment.UserId, role = role.Code, unit = place.Id }), cancellationToken);
            await unit.EnqueueAsync(new RoleRevokedV1(assignment.Id, assignment.UserId, role.Code, place.Id), $"{operation}:{idempotencyKey}", cancellationToken);
            return new StoredResponse(200, JsonSerializer.Serialize(new AccessRevokeRoleResponse(assignment.Id, now, context.Actor, seq), Json));
        }, cancellationToken);
    }

    /// <summary>BR-ACC08: a role is created from permissions the creator holds over the whole company, and never edited after.</summary>
    public Task<CommandResult> CreateRoleAsync(ICommandContext context, CreateRole command, string idempotencyKey, CancellationToken cancellationToken)
    {
        const string operation = "access.role.create";
        return IdempotentCommand.RunAsync(units, context, idempotencyKey, operation, RequestFingerprint.Of(command), async unit =>
        {
            var now = Now();
            var code = AccessRules.RoleCode(command.Code);
            var name = AccessRules.RoleName(command.Name);
            var description = AccessRules.Description(command.Description);
            var wanted = (command.Permissions ?? []).Select(p => p?.Trim() ?? string.Empty).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
            if (wanted.Count == 0)
            {
                throw new DomainException("access.role_empty", "الدور يحتاج صلاحية واحدة على الأقل.");
            }

            await store.LockAsync(unit, cancellationToken);
            var catalog = (await store.PermissionsAsync(unit, cancellationToken)).Select(p => p.Code).ToHashSet(StringComparer.Ordinal);
            var unknown = wanted.Where(p => !catalog.Contains(p)).ToList();
            if (unknown.Count > 0)
            {
                throw new DomainException("access.permission_unknown", "صلاحيات غير موجودة في القائمة: " + string.Join("، ", unknown) + ".");
            }

            var head = await store.HeadOfficeAsync(unit, cancellationToken);
            if (Actors.UserId(context.Actor) is { } actor)
            {
                var held = await store.HeldOverUnitAsync(unit, actor, head.Id, now, cancellationToken);
                if (!held.Contains(Permissions.RolesManage))
                {
                    throw new AccessDeniedException("access.denied", "إنشاء الأدوار يحتاج صلاحية «إنشاء أدوار جديدة» على المنشأة كلها.");
                }

                var notHeld = AccessRules.NotHeld(wanted, held);
                if (notHeld.Count > 0)
                {
                    throw new AccessDeniedException("access.escalation", "لا تُنشئ دورًا بصلاحيات لا تملكها على المنشأة كلها: " + string.Join("، ", notHeld) + ".");
                }
            }
            else if (!Actors.IsSystem(context.Actor))
            {
                throw new AccessDeniedException("access.denied", "لا يُعرف من يطلب هذا. سجّل الدخول.");
            }

            if (await store.RoleAsync(unit, code, cancellationToken) is not null)
            {
                throw new DomainException("access.role_code_taken", $"الرمز {code} مستخدم لدور آخر. اختر رمزًا آخر.");
            }

            var role = new Role(code, name, description, false, wanted);
            await store.InsertRoleAsync(unit, role, now, context.Actor, cancellationToken);
            var seq = await unit.AuditAsync(new AuditEntry(operation, "role", code, role), cancellationToken);
            await unit.EnqueueAsync(new RoleCreatedV1(code, wanted), $"{operation}:{idempotencyKey}", cancellationToken);
            return new StoredResponse(201, JsonSerializer.Serialize(new AccessCreateRoleResponse(
                role.Code, role.Name, role.Description, role.IsSystem, role.Permissions, seq), Json));
        }, cancellationToken);
    }

    /// <summary>
    /// First administrator of a tenant (the migrator, a system actor). Gives the role at the head office; when the user
    /// already holds it there, nothing changes and nothing is audited, so setup can run again safely.
    /// </summary>
    public async Task<bool> BootstrapAsync(ICommandContext context, string username, string roleCode, CancellationToken cancellationToken)
    {
        if (!Actors.IsSystem(context.Actor))
        {
            throw new AccessDeniedException("access.denied", "الإسناد الأولي للمرحِّل فقط.");
        }

        await using var unit = await units.BeginAsync(context, cancellationToken);
        var now = Now();
        var head = await store.HeadOfficeAsync(unit, cancellationToken);
        var user = await users.FindByUsernameAsync(unit, username, cancellationToken)
            ?? throw new DomainException("access.user_not_found", "لا يوجد مستخدم بهذا الاسم في المنشأة.");
        await store.LockAsync(unit, cancellationToken);
        if (await store.LiveAssignmentExistsAsync(unit, user.Id, roleCode, head.Id, now, cancellationToken))
        {
            return false;
        }

        var role = await store.RoleAsync(unit, roleCode, cancellationToken)
            ?? throw new DomainException("access.role_not_found", "الدور غير موجود.");
        var assignment = new Assignment(Guid.CreateVersion7(new DateTimeOffset(now)), user.Id, role.Code, head.Id, now, null, now, context.Actor, null, null);
        await store.InsertAssignmentAsync(unit, assignment, cancellationToken);
        await unit.AuditAsync(new AuditEntry("access.role.grant", "role_assignment", assignment.Id.ToString(), new { user = user.Id, role = role.Code, unit = head.Id, bootstrap = true }), cancellationToken);
        await unit.EnqueueAsync(new RoleGrantedV1(assignment.Id, user.Id, role.Code, head.Id, null), "access.role.bootstrap:" + assignment.Id, cancellationToken);
        await unit.CommitAsync(cancellationToken);
        return true;
    }

    /// <summary>BR-ACC01 + BR-ACC02 (+ BR-ACC06 on revoke): manage grants over the unit, and hold every permission of the role there.</summary>
    private async Task WithinWhatTheyHoldAsync(IUnitOfWork unit, Guid actor, Role role, UnitRef place, string verb, DateTime now, CancellationToken cancellationToken)
    {
        var held = await store.HeldOverUnitAsync(unit, actor, place.Id, now, cancellationToken);
        if (!held.Contains(Permissions.GrantsManage))
        {
            throw new AccessDeniedException("access.denied", $"ليست لديك صلاحية «منح الأدوار وسحبها» في {place.Code} — {place.Name}. اطلبها ممن يدير الصلاحيات فيها.");
        }

        var notHeld = AccessRules.NotHeld(role.Permissions, held);
        if (notHeld.Count > 0)
        {
            throw new AccessDeniedException("access.escalation", $"لا {verb} دور «{role.Name}» في {place.Code}: فيه صلاحيات لا تملكها هناك ({string.Join("، ", notHeld)}).");
        }
    }

    /// <summary>
    /// AC-2 (owner, 2026-12-09): whoever holds the right to grant only for a time grants only for a time, ending with that right
    /// or before it. <paramref name="grantorEnds"/> is when the grantor's right to grant over the unit ends; null means never.
    /// </summary>
    private static void EndsWithTheGrantor(DateTime? validTo, DateTime? grantorEnds)
    {
        if (grantorEnds is { } end && (validTo is null || validTo.Value > end))
        {
            throw new AccessDeniedException("access.grant_outlives_grantor",
                $"صلاحيتك في منح الأدوار تنتهي في {end.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture)} (UTC)، فلا تمنح إلا دورًا مؤقتًا ينتهي في هذا الموعد أو قبله.");
        }
    }

    /// <summary>BR-ACC04: a role that carries a company-wide permission sits at the head office only.</summary>
    private async Task CompanyRolesStayAtHeadOfficeAsync(IUnitOfWork unit, Role role, UnitRef place, CancellationToken cancellationToken)
    {
        if (place.IsHeadOffice)
        {
            return;
        }

        var company = (await store.PermissionsAsync(unit, cancellationToken)).Where(p => p.Scope == PermissionScope.Company).Select(p => p.Code).ToHashSet(StringComparer.Ordinal);
        var offending = role.Permissions.Where(company.Contains).ToList();
        if (offending.Count > 0)
        {
            throw new DomainException("access.company_role_below_head_office", $"دور «{role.Name}» فيه صلاحيات على المنشأة كلها ({string.Join("، ", offending)})، فيُسند في المركز الرئيسي فقط.");
        }
    }

    private async Task<UnitRef> ActiveUnitAsync(IUnitOfWork unit, Guid id, CancellationToken cancellationToken)
    {
        var found = await store.UnitAsync(unit, id, cancellationToken)
            ?? throw new DomainException("access.unit_not_found", "الوحدة غير موجودة في منشأتك. اخترها من الشجرة.");
        if (!found.IsActive)
        {
            throw new DomainException("access.unit_closed", $"الوحدة {found.Code} مغلقة، فلا تُسند فيها أدوار.");
        }

        return found;
    }

    private DateTime Now()
    {
        var now = clock.GetUtcNow().UtcDateTime;
        return new DateTime(now.Ticks - (now.Ticks % 10), DateTimeKind.Utc);
    }
}
