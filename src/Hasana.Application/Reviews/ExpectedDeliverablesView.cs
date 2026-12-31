using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>The Expected deliverables of a task in the order they were added, and whether the reader may change them now.</summary>
public sealed record ExpectedDeliverablesView(IReadOnlyList<ExpectedDeliverableView> Items, bool CanChange)
{
    /// <summary>No Expected deliverables, for a reader who may not add any.</summary>
    public static ExpectedDeliverablesView NONE { get; } = new([], false);

    /// <summary>The view of <paramref name="items" />, whose kinds and approvers are loaded, for a reader who may change them when <paramref name="canChange" />.</summary>
    public static ExpectedDeliverablesView From(IEnumerable<ExpectedDeliverable> items, bool canChange) => new(items.Select(ExpectedDeliverableView.From).ToList(), canChange);

    /// <summary>The list with <paramref name="item" /> in the place of the one with its id, or at the end when it has none.</summary>
    public ExpectedDeliverablesView With(ExpectedDeliverableView item) =>
        this with { Items = Items.Any(own => own.Id == item.Id) ? Items.Select(own => own.Id == item.Id ? item : own).ToList() : [.. Items, item] };

    /// <summary>The list without the one with <paramref name="id" />.</summary>
    public ExpectedDeliverablesView Without(long id) => this with { Items = Items.Where(own => own.Id != id).ToList() };
}
