using Estr.Contracts.Abstractions;
using System.Text.Json;
using Estr.Application;
using Estr.Kernel;
using Estr.Platform.Lists.Contracts;
using Estr.Platform.Lists.Domain;

namespace Estr.Platform.Lists.Application;

public sealed record CreateChoiceList(string? Code, string? Name, string? Description);

public sealed record AddChoiceItem(string? Code, string? Name, string? Description, int? SortOrder, string? BehavesLike, DateOnly? ValidFrom);

/// <summary>A full replacement of what may change on a tenant item. A null <c>ValidTo</c> means no end.</summary>
public sealed record UpdateChoiceItem(string? Name, string? Description, int? SortOrder, DateOnly? ValidTo);

public sealed record ChoiceListView(
    string Code, string Name, string Description, string Level, string LevelName, string Module, bool IsProduct,
    bool BehaviorRequired, int MaxItems, bool CanAddItems)
{
    public static ChoiceListView From(ChoiceList l) => new(
        l.Code, l.Name, l.Description, ChoiceRules.LevelCode(l.Level), ChoiceRules.LevelName(l.Level), l.Module, l.IsProduct,
        l.BehaviorRequired, l.MaxItems, l.Level != ListLevel.System);
}

/// <summary>
/// An item as people read it. <c>State</c> on the day asked: in_force, upcoming or ended. <c>Editable</c>: a tenant item.
/// </summary>
public sealed record ChoiceItemView(
    string Code, string Name, string Description, int SortOrder, bool IsProduct, string? BehavesLike, string? Behavior,
    DateOnly ValidFrom, DateOnly? ValidTo, string State, bool Editable, long AuditSeq)
{
    public static ChoiceItemView From(ChoiceItem i, DateOnly day, long auditSeq = 0) => new(
        i.Code, i.Name, i.Description, i.SortOrder, i.IsProduct, i.BehavesLike, i.Behavior, i.ValidFrom, i.ValidTo,
        i.InForceOn(day) ? "in_force" : i.ValidFrom > day ? "upcoming" : "ended", !i.IsProduct, auditSeq);
}

/// <summary>
/// Changes to lists. Each is a single transaction holding the change, its audit line, its outbox event and its idempotency
/// answer, under the list's lock (BR-LST07 is checked against every item of the list).
/// </summary>
public sealed class ListCommands(IUnitOfWorkFactory units, IListStore store, IAccessGuard access, TimeProvider clock)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>BR-LST08: a tenant makes lists of its own; their codes are in its namespace.</summary>
    public Task<CommandResult> CreateListAsync(ICommandContext context, CreateChoiceList command, string idempotencyKey, CancellationToken cancellationToken)
    {
        const string operation = "lists.list.create";
        return IdempotentCommand.RunAsync(units, context, idempotencyKey, operation, RequestFingerprint.Of(command), async unit =>
        {
            await access.DemandCompanyAsync(unit, context, ListsPermissions.DefinitionsManage, cancellationToken);
            var name = ChoiceRules.Name(command.Name, "القائمة");
            var description = ChoiceRules.Description(command.Description);
            await store.LockCatalogAsync(unit, cancellationToken);
            if (await store.TenantListsAsync(unit, cancellationToken) >= ChoiceRules.MaxTenantLists)
            {
                throw new DomainException("lists.too_many_lists", $"للمنشأة {ChoiceRules.MaxTenantLists} قائمة، وهو الحد. استعمل قائمة موجودة بدل إنشاء جديدة.");
            }

            var existing = (await store.ListsAsync(unit, Today(), cancellationToken)).Select(l => l.List.Code).ToHashSet(StringComparer.Ordinal);
            var code = ChoiceRules.TenantCode(command.Code, existing.Contains, "القائمة", 60);
            var list = new ChoiceList(code, name, description, ListLevel.User, "tenant", IsProduct: false, BehaviorRequired: false, ChoiceRules.TenantListItems);
            await store.InsertListAsync(unit, list, Now(), context.Actor, cancellationToken);
            await unit.AuditAsync(new AuditEntry(operation, "choice_list", code, ChoiceListView.From(list)), cancellationToken);
            await unit.EnqueueAsync(new ChoiceListCreatedV1(code, name), $"{operation}:{idempotencyKey}", cancellationToken);
            return new StoredResponse(201, JsonSerializer.Serialize(ChoiceListView.From(list), Json));
        }, cancellationToken);
    }

    /// <summary>BR-LST01 … BR-LST07: an item joins an extensible or tenant list, in the tenant's namespace, from today or later.</summary>
    public Task<CommandResult> AddItemAsync(ICommandContext context, string listCode, AddChoiceItem command, string idempotencyKey, CancellationToken cancellationToken)
    {
        const string operation = "lists.item.add";
        return IdempotentCommand.RunAsync(units, context, idempotencyKey, operation, RequestFingerprint.Of(new { listCode, command }), async unit =>
        {
            await access.DemandCompanyAsync(unit, context, ListsPermissions.ItemsManage, cancellationToken);
            await store.LockListAsync(unit, listCode, cancellationToken);
            var list = await ListAsync(unit, listCode, cancellationToken);
            var items = await store.ItemsAsync(unit, list.Code, cancellationToken);
            ChoiceRules.EnsureCanAdd(list, items.Count);

            var today = Today();
            var name = ChoiceRules.Name(command.Name, "العنصر");
            var codes = items.Select(i => i.Code).ToHashSet(StringComparer.Ordinal);
            var code = ChoiceRules.TenantCode(command.Code, codes.Contains, "عناصر القائمة", 40);
            var from = ChoiceRules.ValidFrom(command.ValidFrom, today);
            var behavesLike = ChoiceRules.BehavesLike(list, command.BehavesLike, items, today);
            ChoiceRules.EnsureNameFree(items, name, from, null, except: null);

            var item = new ChoiceItem(list.Code, code, name, ChoiceRules.Description(command.Description), ChoiceRules.SortOrder(command.SortOrder, items),
                IsProduct: false, behavesLike, from, null);
            await store.InsertItemAsync(unit, item, Now(), context.Actor, cancellationToken);
            var seq = await unit.AuditAsync(new AuditEntry(operation, "choice_item", $"{list.Code}/{code}", ChoiceItemView.From(item, today)), cancellationToken);
            await unit.EnqueueAsync(new ChoiceItemChangedV1(list.Code, code, "added", from, null), $"{operation}:{idempotencyKey}", cancellationToken);
            return new StoredResponse(201, JsonSerializer.Serialize(ChoiceItemView.From(item, today, seq), Json));
        }, cancellationToken);
    }

    /// <summary>
    /// BR-LST03, BR-LST04: a tenant item's name, description, order and end change; its code, start and behaviour never do.
    /// Ending is setting <c>ValidTo</c>; reopening is clearing it.
    /// </summary>
    public Task<CommandResult> UpdateItemAsync(
        ICommandContext context, string listCode, string itemCode, UpdateChoiceItem command, string idempotencyKey, CancellationToken cancellationToken)
    {
        const string operation = "lists.item.update";
        return IdempotentCommand.RunAsync(units, context, idempotencyKey, operation, RequestFingerprint.Of(new { listCode, itemCode, command }), async unit =>
        {
            await access.DemandCompanyAsync(unit, context, ListsPermissions.ItemsManage, cancellationToken);
            await store.LockListAsync(unit, listCode, cancellationToken);
            var list = await ListAsync(unit, listCode, cancellationToken);
            var items = await store.ItemsAsync(unit, list.Code, cancellationToken);
            var item = items.FirstOrDefault(i => i.Code == itemCode)
                ?? throw new NotFoundException("lists.item_unknown", $"لا يوجد في «{list.Name}» عنصر برمز {itemCode}.");
            ChoiceRules.EnsureCanChange(item);

            var today = Today();
            var name = ChoiceRules.Name(command.Name, "العنصر");
            var to = ChoiceRules.NewEnd(item.ValidTo, command.ValidTo, item.ValidFrom, today);
            ChoiceRules.EnsureNameFree(items, name, item.ValidFrom, to, except: item.Code);
            var changed = item with
            {
                Name = name,
                Description = ChoiceRules.Description(command.Description),
                SortOrder = ChoiceRules.SortOrder(command.SortOrder ?? item.SortOrder, items),
                ValidTo = to,
            };

            await store.UpdateItemAsync(unit, changed, Now(), context.Actor, cancellationToken);
            var seq = await unit.AuditAsync(
                new AuditEntry(operation, "choice_item", $"{list.Code}/{item.Code}", new { from = ChoiceItemView.From(item, today), to = ChoiceItemView.From(changed, today) }),
                cancellationToken);
            await unit.EnqueueAsync(new ChoiceItemChangedV1(list.Code, item.Code, "updated", changed.ValidFrom, changed.ValidTo), $"{operation}:{idempotencyKey}", cancellationToken);
            return new StoredResponse(200, JsonSerializer.Serialize(ChoiceItemView.From(changed, today, seq), Json));
        }, cancellationToken);
    }

    private async Task<ChoiceList> ListAsync(IUnitOfWork unit, string listCode, CancellationToken cancellationToken) =>
        await store.FindListAsync(unit, listCode, cancellationToken)
            ?? throw new NotFoundException("lists.list_unknown", $"لا توجد قائمة برمز {listCode}.");

    private DateOnly Today() => BusinessDate.Today(clock);

    private DateTime Now()
    {
        var now = clock.GetUtcNow().UtcDateTime;
        return new DateTime(now.Ticks - (now.Ticks % 10), DateTimeKind.Utc);
    }
}
