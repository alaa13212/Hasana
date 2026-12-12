using Hasana.Application.Inbox;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Domain.Inbox;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IInboxService" /> whose items the test sets and whose changes it records.</summary>
internal sealed class StubInboxService : IInboxService
{
    public static readonly DateTimeOffset POSTED = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);

    private static readonly PersonSummary MONA = new(8, "Mona Al-Saud", "mona@alnoor.example");

    public List<InboxItemView> Items { get; } =
    [
        new InboxItemView(1, NoticeKind.Assigned, MONA, 21, 1, "\u2068Mona Al-Saud\u2069 assigned you \u2068Set up the rig\u2069", POSTED.AddHours(2), true),
        new InboxItemView(2, NoticeKind.Assigned, MONA, 22, 1, "\u2068Mona Al-Saud\u2069 assigned you \u2068Review shots\u2069", POSTED.AddHours(1), false),
        new InboxItemView(3, NoticeKind.MentionedYou, MONA, 21, 1, "\u2068Mona Al-Saud\u2069 mentioned you in a comment on \u2068Set up the rig\u2069", POSTED, true),
    ];

    /// <summary>What every change refuses with, or null to accept it.</summary>
    public Refusal? Refusal { get; set; }

    public List<InboxQueue> Seen { get; } = new();

    public List<SnoozeInboxItemForm> Snoozed { get; } = new();

    public List<long> Archived { get; } = new();

    public List<InboxQueue> Read { get; } = new();

    /// <summary>The items snoozed before the test started, each with when it returns.</summary>
    public List<InboxItemView> Away { get; } = new();

    /// <summary>The items archived before the test started.</summary>
    public List<InboxItemView> PutAway { get; } = new();

    public List<long> SeenItems { get; } = new();

    public List<long> Restored { get; } = new();

    public Task<IReadOnlyList<InboxQueueSummary>> GetQueuesAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<InboxQueueSummary>>(Enum.GetValues<InboxQueue>().Select(queue => new InboxQueueSummary(queue, Items.Count(item => InboxItem.QueueOf(item.Kind) == queue && item.IsNew))).ToList());

    public Task<IReadOnlyList<InboxItemView>> GetItemsAsync(InboxQueue queue, CancellationToken cancellationToken)
    {
        Read.Add(queue);
        return Task.FromResult<IReadOnlyList<InboxItemView>>(Items.Where(item => InboxItem.QueueOf(item.Kind) == queue).ToList());
    }

    public Task MarkQueueSeenAsync(InboxQueue queue, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        Seen.Add(queue);
        for (int index = 0; index < Items.Count; index++)
            Items[index] = InboxItem.QueueOf(Items[index].Kind) == queue ? Items[index] with { IsNew = false } : Items[index];

        return Task.CompletedTask;
    }

    public Task SnoozeAsync(SnoozeInboxItemForm form, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        Snoozed.Add(new SnoozeInboxItemForm { ItemId = form.ItemId, Period = form.Period });
        Items.RemoveAll(item => item.Id == form.ItemId);
        return Task.CompletedTask;
    }

    public Task ArchiveAsync(long itemId, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        Archived.Add(itemId);
        Items.RemoveAll(item => item.Id == itemId);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<InboxItemView>> GetSnoozedAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<InboxItemView>>(Away.ToList());

    public Task<IReadOnlyList<InboxItemView>> GetArchivedAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<InboxItemView>>(PutAway.ToList());

    public Task MarkSeenAsync(long itemId, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        SeenItems.Add(itemId);
        int index = Items.FindIndex(item => item.Id == itemId);
        Items[index] = Items[index] with { IsNew = false };
        return Task.CompletedTask;
    }

    public Task RestoreAsync(long itemId, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        Restored.Add(itemId);
        Away.RemoveAll(item => item.Id == itemId);
        PutAway.RemoveAll(item => item.Id == itemId);
        return Task.CompletedTask;
    }

    private void RefuseIfSet()
    {
        if (Refusal is { } refusal)
            throw new RefusedException(refusal);
    }
}
