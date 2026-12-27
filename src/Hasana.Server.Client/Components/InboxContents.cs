using Hasana.Application.Inbox;
using Hasana.Application.Intake;
using Hasana.Domain.Inbox;
using Hasana.Server.Client.Pages;

namespace Hasana.Server.Client.Components;

/// <summary>What the Inbox shows: its queues with their counts, the Intakes the person triages, null for none, and the items of each view read so far.</summary>
public sealed record InboxContents(IReadOnlyList<InboxQueueSummary> Queues, IReadOnlyList<IntakeGroup>? Intake, IReadOnlyDictionary<InboxView, IReadOnlyList<InboxItemView>> Lists)
{
    /// <summary>The items new in some queue, once each, as far as they are read.</summary>
    private IEnumerable<InboxItemView> New => Lists.Where(list => list.Key == InboxView.All || InboxPage.QueueOf(list.Key) is not null).SelectMany(list => list.Value).DistinctBy(item => item.Id).Where(item => item.IsNew);

    /// <summary>The items of <paramref name="view" />, none for the Intakes; null while they are not read.</summary>
    public IReadOnlyList<InboxItemView>? ListOf(InboxView view) => view == InboxView.Intake ? [] : Lists.GetValueOrDefault(view);

    /// <summary>The contents with the items with <paramref name="itemIds" /> seen.</summary>
    public InboxContents WithSeen(IReadOnlySet<long> itemIds) => Recounted(this with { Lists = Each(items => items.Select(item => itemIds.Contains(item.Id) ? item.AsSeen() : item).ToList()) });

    /// <summary>The contents with everything in <paramref name="queues" /> seen.</summary>
    public InboxContents WithSeen(IReadOnlyList<InboxQueue> queues) => this with
    {
        Lists = Each(items => items.Select(item => queues.Contains(QueueOf(item)) ? item.AsSeen() : item).ToList()),
        Queues = Queues.Select(summary => queues.Contains(summary.Queue) ? summary.WithNew(0) : summary).ToList(),
    };

    /// <summary>The contents without the items with <paramref name="itemIds" />, which <paramref name="places" /> hold from now on and are read again for.</summary>
    public InboxContents Without(IReadOnlySet<long> itemIds, IReadOnlyList<InboxView> places) => Recounted(this with
    {
        Lists = Each(items => items.Where(item => !itemIds.Contains(item.Id)).ToList()).Where(list => !places.Contains(list.Key)).ToDictionary(),
    });

    /// <summary>The contents with <paramref name="items" /> of <paramref name="view" /> back in it.</summary>
    public InboxContents WithBack(InboxView view, IReadOnlyList<InboxItemView> items) => ListOf(view) is not { } listed
        ? this
        : Recounted(With(view, listed.Concat(items).DistinctBy(item => item.Id).ToList()));

    /// <summary>The contents with <paramref name="items" /> as those of <paramref name="view" />.</summary>
    public InboxContents With(InboxView view, IReadOnlyList<InboxItemView> items) => this with { Lists = new Dictionary<InboxView, IReadOnlyList<InboxItemView>>(Lists) { [view] = items } };

    private static InboxQueue QueueOf(InboxItemView item) => NoticeFacts.Of(item.Kind).Queue;

    private Dictionary<InboxView, IReadOnlyList<InboxItemView>> Each(Func<IReadOnlyList<InboxItemView>, IReadOnlyList<InboxItemView>> change) => Lists.ToDictionary(list => list.Key, list => change(list.Value));

    /// <summary><paramref name="changed" /> with its queues counting as many new items more or fewer as its lists hold than these.</summary>
    private InboxContents Recounted(InboxContents changed)
    {
        Dictionary<InboxQueue, int> before = CountNew();
        Dictionary<InboxQueue, int> after = changed.CountNew();
        return changed with { Queues = Queues.Select(summary => summary.WithNew(Math.Max(0, summary.NewCount + after.GetValueOrDefault(summary.Queue) - before.GetValueOrDefault(summary.Queue)))).ToList() };
    }

    /// <summary>How many new items each queue lists, an Inbox group counting as one.</summary>
    private Dictionary<InboxQueue, int> CountNew() => New.GroupBy(QueueOf).ToDictionary(queue => queue.Key, queue => queue.DistinctBy(item => (item.Group?.Id, LoneId: item.Group is null ? item.Id : 0)).Count());
}
