using Hasana.Application.Reviews;
using Hasana.Domain.Reviews;

namespace Hasana.Server.Client.Components;

/// <summary>A row of the list of what is expected: an Expected deliverable with the Deliverable it became, null for none, or a Deliverable nobody expected.</summary>
public sealed record ExpectedRow(ExpectedDeliverableView? Item, DeliverableView? Deliverable)
{
    /// <summary>Where it stands.</summary>
    public ExpectedState State => Item?.State ?? Deliverable!.ExpectedState;

    /// <summary>What tells it from the other rows.</summary>
    public object Key => (Item is not null, Item?.Id ?? Deliverable!.Id);

    /// <summary>The rows of <paramref name="items" /> in the order they were added, then of those of <paramref name="deliverables" /> nobody expected, without what was set aside.</summary>
    public static IEnumerable<ExpectedRow> ListOf(IReadOnlyList<ExpectedDeliverableView> items, IReadOnlyList<DeliverableView> deliverables) =>
    [
        .. items.Select(item => new ExpectedRow(item, deliverables.FirstOrDefault(deliverable => deliverable.Id == item.DeliverableId))),
        .. deliverables.Where(deliverable => !deliverable.IsSetAside && items.All(item => item.DeliverableId != deliverable.Id)).Select(deliverable => new ExpectedRow(null, deliverable)),
    ];
}
