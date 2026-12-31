using System.Text.Json.Serialization;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>The Expected deliverables of a task in the order they were added, and whether the reader may add one now.</summary>
public sealed record ExpectedDeliverablesView(IReadOnlyList<ExpectedDeliverableView> Items, bool CanAdd)
{
    /// <summary>No Expected deliverables, for a reader who may not add any.</summary>
    public static ExpectedDeliverablesView NONE { get; } = new([], false);

    /// <summary>How many are delivered.</summary>
    public ExpectedProgress Progress => ExpectedProgress.Of(Items.Select(item => item.State));

    /// <summary>What those that are needed and not delivered go by.</summary>
    [JsonIgnore]
    public IReadOnlyList<ExpectedDeliverableName> MissingNames => Items.Where(item => item.IsMissing).Select(item => item.GoesBy).ToList();

    /// <summary>Whether the task lists any.</summary>
    [JsonIgnore]
    public bool HasItems => Items.Count > 0;

    /// <summary>The view of <paramref name="items" />; their kinds, approvers and what they were handed over as are loaded.</summary>
    public static ExpectedDeliverablesView From(IEnumerable<ExpectedDeliverable> items, ExpectedReadout readout) =>
        new(items.Select(item => ExpectedDeliverableView.From(item, readout)).ToList(), readout.Viewer.CheckAdd() is null);

    /// <summary>The one that stands as the Deliverable with <paramref name="deliverableId" />, also when it is marked Not needed since; null for none.</summary>
    public ExpectedDeliverableView? StandingAs(long? deliverableId) => deliverableId is null ? null : Items.FirstOrDefault(item => item.DeliverableId == deliverableId);

    /// <summary>Whether the Deliverable with <paramref name="deliverableId" /> is that of one marked Not needed.</summary>
    public bool IsNotNeeded(long deliverableId) => StandingAs(deliverableId) is { State: ExpectedState.NotNeeded };

    /// <summary>Whether what is asked of <paramref name="deliverable" /> may change: not when it is that of one marked Not needed or, beside a list, was set aside.</summary>
    public bool IsChangeable(DeliverableView deliverable) => !IsNotNeeded(deliverable.Id) && !(deliverable.IsSetAside && HasItems);

    /// <summary>The list with <paramref name="item" /> in the place of the one with its id, or at the end when it has none.</summary>
    public ExpectedDeliverablesView With(ExpectedDeliverableView item) =>
        this with { Items = Items.Any(own => own.Id == item.Id) ? Items.Select(own => own.Id == item.Id ? item : own).ToList() : [.. Items, item] };

    /// <summary>The list with <paramref name="change" /> made of the one with <paramref name="id" />.</summary>
    public ExpectedDeliverablesView With(long id, Func<ExpectedDeliverableView, ExpectedDeliverableView> change) => this with { Items = Items.Select(own => own.Id == id ? change(own) : own).ToList() };

    /// <summary>The list as <paramref name="review" /> leaves it where a Deliverable stands otherwise than in <paramref name="before" />, null for no review.</summary>
    public ExpectedDeliverablesView Following(WorkReviewView? before, WorkReviewView review) => this with
    {
        Items = Items.Select(item => StateOf(review, item) is { } state && StateOf(before, item) is { } old && state != old ? item.Following(state) : item).ToList(),
    };

    /// <summary>The list without the one with <paramref name="id" />.</summary>
    public ExpectedDeliverablesView Without(long id) => this with { Items = Items.Where(own => own.Id != id).ToList() };

    /// <summary>Where <paramref name="review" /> has the Deliverable of <paramref name="item" />; null for none.</summary>
    private static ExpectedState? StateOf(WorkReviewView? review, ExpectedDeliverableView item) => review?.Deliverables.FirstOrDefault(deliverable => deliverable.Id == item.DeliverableId)?.ExpectedState;
}
