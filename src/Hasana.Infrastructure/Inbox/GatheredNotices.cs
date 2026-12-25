using Hasana.Application.Inbox;
using Hasana.Domain.Inbox;
using Hasana.Domain.People;
using Hasana.Infrastructure.Database;

namespace Hasana.Infrastructure.Inbox;

internal sealed class GatheredNotices(HasanaDbContext db, IEnumerable<INoticeChannel> channels) : IGatheredNotices
{
    private readonly List<Told> _gathered = [];

    /// <summary>The transaction of the change the notices were gathered in; null for a single save without one.</summary>
    private Guid? _transactionId;

    public void Add(Notice notice, IReadOnlyList<Person> recipients)
    {
        DropOfOtherChange();
        _gathered.AddRange(recipients.Select(recipient => new Told(notice, recipient)));
    }

    public async Task<bool> DeliverAsync(CancellationToken cancellationToken)
    {
        DropOfOtherChange();
        if (_gathered.Count == 0)
            return false;

        List<DeliveredNotice> delivered = OnePerTask(_gathered);
        _gathered.Clear();
        db.InboxItems.AddRange(delivered.Select(told => told.Item));
        foreach (INoticeChannel channel in channels)
            await channel.DeliverAsync(delivered, cancellationToken);

        return true;
    }

    /// <summary>Of <paramref name="gathered" />, in its order, reminders, what is about no task and, for each person and task, what asks most with the others behind it.</summary>
    private static List<DeliveredNotice> OnePerTask(IReadOnlyList<Told> gathered)
    {
        Dictionary<Told, List<Told>> byLeading = gathered.Where(item => item.IsReducible)
            .GroupBy(item => (item.Recipient.Id, item.Notice.TaskId))
            .Select(told => told.OrderBy(item => item.Notice.WeightFor(item.Recipient.Id)).ToList())
            .ToDictionary<List<Told>, Told>(told => told[0], ReferenceEqualityComparer.Instance);
        return gathered.Where(item => !item.IsReducible || byLeading.ContainsKey(item))
            .Select(item => DeliveredNotice.Of(item.Recipient, byLeading.GetValueOrDefault(item, [item]).Select(told => told.Notice).ToList()))
            .ToList();
    }

    /// <summary>Drops what a change that was never saved left behind.</summary>
    private void DropOfOtherChange()
    {
        Guid? open = db.Database.CurrentTransaction?.TransactionId;
        if (open == _transactionId)
            return;

        _gathered.Clear();
        _transactionId = open;
    }

    private sealed record Told(Notice Notice, Person Recipient)
    {
        /// <summary>Whether it gives way to another notice about its task that asks more.</summary>
        public bool IsReducible => Notice is { TaskId: not null, IsReminder: false };
    }
}
