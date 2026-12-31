using Hasana.Application.Inbox;
using Hasana.Application.Tasks;
using Hasana.Domain.Extensions;
using Hasana.Domain.Inbox;

namespace Hasana.Server.Client.Components;

/// <summary>A row of the Inbox: one item, an Inbox group by its items, the newest first, or an item of an unfolded group below its row.</summary>
public sealed record InboxRow
{
    /// <summary>The items the row stands for, the newest first.</summary>
    public IReadOnlyList<InboxItemView> Items { get; }

    /// <summary>Whether the row is one of an unfolded group.</summary>
    public bool IsWithin { get; private init; }

    /// <summary>The item the row shows, for a group its newest.</summary>
    public InboxItemView Item => Items[0];

    public bool IsGroup => Items.Count > 1;

    /// <summary>Whether something in the row is new.</summary>
    public bool IsNew => Items.Any(item => item.IsNew);

    /// <summary>Whether something in the row waits for an answer of the reader or their team, beyond a task to do.</summary>
    public bool IsWaiting => Items.Any(item => item.AccessRequest is not null || (!item.Standing.IsSettled && NoticeFacts.Of(item.Kind) is { Answerer: InboxAnswerer.Reader or InboxAnswerer.Team, Subject: not InboxSubject.Assignment }));

    /// <summary>Whether everything in the row is dealt with, by the reader or another.</summary>
    public bool IsSettled => Items.All(item => item.Standing.IsSettled);

    /// <summary>The key of the words for how the row's item is dealt with.</summary>
    public string SettledKey => NoticeFacts.Of(Item.Kind) switch
    {
        { Subject: InboxSubject.Rule or InboxSubject.DailyCheck } => "NoLongerBroken",
        { Answerer: InboxAnswerer.Others } => "NoLongerLate",
        _ => "NoLongerWaiting",
    };

    /// <summary>The words of the row.</summary>
    public string Text => IsGroup ? Item.Group!.Text : Item.Text;

    /// <summary>The Tags of the task the row is about; none for a group about more than one.</summary>
    public IReadOnlyList<TagSummary> Tags => Items.All(item => item.TaskId == Item.TaskId) ? Item.Tags : [];

    /// <summary>What tells the ids of the row's elements from those of the others.</summary>
    public string Key => IsGroup ? $"group-{Item.Group!.Id.ToInvariantString()}" : Item.Id.ToInvariantString();

    public string ElementId => IsGroup ? $"inbox-{Key}" : $"inbox-item-{Key}";

    /// <summary>The element id of what opens or unfolds the row.</summary>
    public string LinkId => $"inbox-open-{Key}";

    private InboxRow(IReadOnlyList<InboxItemView> items) => Items = items;

    /// <summary><paramref name="items" /> as rows, those of one Inbox group in one, in the order their first comes.</summary>
    public static List<InboxRow> ListOf(IReadOnlyList<InboxItemView> items) =>
        items.GroupBy(item => (item.Group?.Id, LoneId: item.Group is null ? item.Id : 0))
            .Select(row => new InboxRow(row.OrderByDescending(item => item.At).ThenByDescending(item => item.Id).ToList())).ToList();

    /// <summary>The rows below this group once it is unfolded.</summary>
    public IEnumerable<InboxRow> Unfold() => Items.Select(item => new InboxRow([item]) { IsWithin = true });

    /// <summary>Whether the row holds the item with <paramref name="itemId" />.</summary>
    public bool Has(long? itemId) => Items.Any(item => item.Id == itemId);
}
