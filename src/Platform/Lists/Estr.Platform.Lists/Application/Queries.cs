using Estr.Contracts.Abstractions;
using Estr.Application;
using Estr.Kernel;
using Estr.Platform.Lists.Contracts;
using Estr.Platform.Lists.Domain;

namespace Estr.Platform.Lists.Application;

public sealed record ChoiceListSummaryView(ChoiceListView List, int Items, int InForce);

public sealed record ChoiceListDetailView(ChoiceListView List, DateOnly Day, IReadOnlyList<ChoiceItemView> Items);

/// <summary>
/// Reading lists needs only a signed-in user: every form chooses from them. By default a list shows what is in force on the
/// day asked (today); <c>all</c> adds ended and upcoming items, for whoever looks after the list.
/// </summary>
public sealed class ListQueries(IUnitOfWorkFactory units, IListStore store, TimeProvider clock)
{
    public async Task<IReadOnlyList<ChoiceListSummaryView>> ListsAsync(ICommandContext context, CancellationToken cancellationToken)
    {
        await using var unit = await units.BeginAsync(context, cancellationToken);
        var rows = await store.ListsAsync(unit, BusinessDate.Today(clock), cancellationToken);
        return rows.Select(r => new ChoiceListSummaryView(ChoiceListView.From(r.List), r.Items, r.InForce)).ToList();
    }

    public async Task<ChoiceListDetailView> ListAsync(ICommandContext context, string listCode, DateOnly? on, bool all, CancellationToken cancellationToken)
    {
        await using var unit = await units.BeginAsync(context, cancellationToken);
        var list = await store.FindListAsync(unit, listCode, cancellationToken)
            ?? throw new NotFoundException("lists.list_unknown", $"لا توجد قائمة برمز {listCode}.");
        var day = on ?? BusinessDate.Today(clock);
        var items = await store.ItemsAsync(unit, list.Code, cancellationToken);
        var shown = items.Where(i => all || i.InForceOn(day)).Select(i => ChoiceItemView.From(i, day)).ToList();
        return new ChoiceListDetailView(ChoiceListView.From(list), day, shown);
    }

    /// <summary>Checks one value for a date, the way a module will before saving it (the <see cref="IChoiceLists"/> rule).</summary>
    public async Task<ChoiceItemView> CheckAsync(ICommandContext context, string listCode, string itemCode, DateOnly? on, CancellationToken cancellationToken)
    {
        await using var unit = await units.BeginAsync(context, cancellationToken);
        var list = await store.FindListAsync(unit, listCode, cancellationToken)
            ?? throw new NotFoundException("lists.list_unknown", $"لا توجد قائمة برمز {listCode}.");
        var day = on ?? BusinessDate.Today(clock);
        var item = ChoiceRules.InForce(list, await store.FindItemAsync(unit, list.Code, itemCode, cancellationToken), itemCode, day);
        return ChoiceItemView.From(item, day);
    }
}

/// <summary>The contract other modules use, over the caller's unit of work.</summary>
public sealed class ChoiceListsService(IListStore store) : IChoiceLists
{
    public async Task<ChoiceRef> ResolveAsync(IUnitOfWork unit, string listCode, string itemCode, DateOnly onDate, CancellationToken cancellationToken)
    {
        var list = await store.FindListAsync(unit, listCode, cancellationToken)
            ?? throw new InvalidOperationException($"No list '{listCode}': a module asks only for lists its migrations created.");
        var item = ChoiceRules.InForce(list, await store.FindItemAsync(unit, listCode, itemCode, cancellationToken), itemCode, onDate);
        return Ref(item);
    }

    public async Task<ChoiceRef?> DescribeAsync(IUnitOfWork unit, string listCode, string itemCode, CancellationToken cancellationToken) =>
        await store.FindItemAsync(unit, listCode, itemCode, cancellationToken) is { } item ? Ref(item) : null;

    private static ChoiceRef Ref(ChoiceItem i) => new(i.ListCode, i.Code, i.Name, i.Behavior, i.IsProduct);
}
