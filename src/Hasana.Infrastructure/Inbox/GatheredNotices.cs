using Hasana.Application.Inbox;
using Hasana.Domain.Inbox;
using Hasana.Domain.People;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Inbox;

internal sealed class GatheredNotices(HasanaDbContext db, IChangeActor actor, IInboxGroups groups, IReplacedItems replaced, IEnumerable<INoticeChannel> channels) : IGatheredNotices
{
    private readonly List<Told> _gathered = [];

    /// <summary>The tasks that left where the change <see cref="CauseId" /> names put them.</summary>
    private readonly HashSet<long> _movedOn = [];

    /// <summary>The transaction of the change the notices were gathered in; null for a single save without one.</summary>
    private Guid? _transactionId;

    /// <summary>The earlier change the open one goes back to; null when it goes back to none, or a Rule makes it.</summary>
    private Guid? _earlierCauseId;

    /// <summary>What the open change and all that goes back to it have in common.</summary>
    private Guid? CauseId => actor.Rule?.Cause.Id ?? _earlierCauseId ?? db.ChangeId();

    /// <summary>The earlier change the open one goes back to, a Rule's included; null when it goes back to none.</summary>
    private Guid? EarlierChangeId => CauseId == db.ChangeId() ? null : CauseId;

    public void Add(Notice notice, IReadOnlyList<Person> recipients)
    {
        DropOfOtherChange();
        _gathered.AddRange(recipients.Select(recipient => new Told(notice, recipient)));
    }

    public void GoBackTo(Guid? causeId)
    {
        DropOfOtherChange();
        _earlierCauseId = causeId;
    }

    public async Task TakeBackArrivalAsync(long taskId, CancellationToken cancellationToken)
    {
        DropOfOtherChange();
        _movedOn.Add(taskId);
        Guid? causeId = CauseId;
        foreach (AssignmentChange held in await db.AssignmentChanges.Where(change => change.TaskId == taskId && change.CauseId == causeId && change.HeldLandedInTeamId != null).ToListAsync(cancellationToken))
            held.HeldLandedInTeamId = null;
    }

    public async Task<bool> DeliverAsync(CancellationToken cancellationToken)
    {
        DropOfOtherChange();
        if (_gathered.Count == 0 && _movedOn.Count == 0)
            return false;

        List<ToldTogether> told = OnePerTask(_gathered);
        IReadOnlyDictionary<PersonalNotice, InboxGroupKey> keys = await groups.ReadKeysAsync(told.Select(together => new PersonalNotice(together.Leading, together.Recipient.Id)).ToList(), cancellationToken);
        long[] replacedIds = await replaced.FindIdsAsync(told.Select(together => new PersonalNotice(together.Leading, together.Recipient.Id)).ToList(), cancellationToken);
        if (keys.Count > 0 || EarlierChangeId is not null || replacedIds.Length > 0)
            await db.HoldInboxGroupsAsync(ToldGroups.Of(keys, new EarlierItems(EarlierChangeId, TaskIdsOf(told))) with { ReplacedIds = replacedIds }, cancellationToken);

        Dictionary<(long, long?), InboxItem> earlier = await ReadEarlierAsync(told, cancellationToken);
        await PutForwardAsync(earlier.Values.Where(IsLeft).ToList(), cancellationToken);
        List<DeliveredNotice> delivered = [];
        List<InboxItem> behind = [];
        foreach (ToldTogether together in told)
        {
            if (!together.IsReducible || !earlier.Remove((together.Recipient.Id, together.Leading.TaskId), out InboxItem? item))
            {
                delivered.Add(together.ToNew(CauseId));
                continue;
            }

            if (IsLeft(item) || together.Leading.WeightFor(together.Recipient.Id) < WeightOf(item))
            {
                if (!IsLeft(item))
                    behind.Add(InboxItem.CopyBehind(item));

                item.ChangeTo(together.Leading);
                delivered.Add(together.On(item));
            }
            else
                behind.AddRange(together.Notices.Select(notice => InboxItem.Behind(item, notice)));
        }

        db.InboxItems.RemoveRange(earlier.Values.Where(IsLeft));
        _gathered.Clear();
        _movedOn.Clear();
        IReadOnlyList<DeliveredNotice> placed = await replaced.PlaceAsync(await groups.PlaceAsync(delivered, keys, cancellationToken), replacedIds, cancellationToken);
        db.InboxItems.AddRange(placed.Select(notice => notice.Item).Where(item => item.Id == 0));
        db.InboxItems.AddRange(placed.SelectMany(notice => notice.Behind).Concat(behind).Where(item => NoticeFacts.ARRIVALS.Contains(item.InFront!.Kind)));
        foreach (INoticeChannel channel in channels)
        {
            await channel.KeepBehindAsync(behind, cancellationToken);
            await channel.DeliverAsync(placed, cancellationToken);
        }

        return true;
    }

    /// <summary>Of <paramref name="gathered" />, in its order, reminders, what is about no task and, for each person and task, what asks most with the others after it.</summary>
    private static List<ToldTogether> OnePerTask(IReadOnlyList<Told> gathered)
    {
        Dictionary<Told, List<Told>> byLeading = gathered.Where(item => item.IsReducible)
            .GroupBy(item => (item.Recipient.Id, item.Notice.TaskId))
            .Select(told => told.OrderBy(item => item.Notice.WeightFor(item.Recipient.Id)).ToList())
            .ToDictionary<List<Told>, Told>(told => told[0], ReferenceEqualityComparer.Instance);
        return gathered.Where(item => !item.IsReducible || byLeading.ContainsKey(item))
            .Select(item => new ToldTogether(item.Recipient, byLeading.GetValueOrDefault(item, [item]).Select(told => told.Notice).ToList(), item.IsReducible))
            .ToList();
    }

    /// <summary>Whether <paramref name="item" /> tells of a task waiting where the open change took it away.</summary>
    private bool IsLeft(InboxItem item) => NoticeFacts.ARRIVALS.Contains(item.Kind) && _movedOn.Contains(item.TaskId!.Value);

    private static NoticeWeight WeightOf(InboxItem item) => NoticeFacts.WeightOf(item.Kind, item.Queue);

    /// <summary>Makes each of <paramref name="left" /> tell what asks most of its recipient behind it, and drops the arrivals behind it; one with nothing else behind it stays as it is.</summary>
    private async Task PutForwardAsync(IReadOnlyList<InboxItem> left, CancellationToken cancellationToken)
    {
        if (left.Count == 0)
            return;

        long[] leftIds = left.Select(item => item.Id).ToArray();
        List<InboxItem> kept = await db.InboxItems.Include(item => item.ReviewRounds).Include(item => item.DecisionRounds).AsSplitQuery()
            .Where(item => item.InFrontId != null && leftIds.Contains(item.InFrontId.Value)).OrderBy(item => item.Id).ToListAsync(cancellationToken);
        ILookup<long, InboxItem> standing = kept.Where(item => !IsLeft(item)).ToLookup(item => item.InFrontId!.Value);
        db.InboxItems.RemoveRange(kept.Where(IsLeft));
        foreach (InboxItem item in left)
        {
            if (standing[item.Id].MinBy(WeightOf) is not { } weightiest)
                continue;

            item.ChangeTo(weightiest);
            db.InboxItems.Remove(weightiest);
        }
    }

    /// <summary>
    ///     The newest item by recipient and task that already tells in the Inbox of the earlier change the open one goes back to: those of people whom
    ///     <paramref name="told" /> tells of the same task, and those of the tasks that moved on; unless a Rule makes the open change, only those that tell what a Rule did.
    /// </summary>
    private async Task<Dictionary<(long, long?), InboxItem>> ReadEarlierAsync(IReadOnlyList<ToldTogether> told, CancellationToken cancellationToken)
    {
        if (EarlierChangeId is not { } causeId)
            return [];

        bool isByRule = actor.Rule is not null;
        long[] taskIds = TaskIdsOf(told);
        List<InboxItem> items = await db.InboxItems.Include(item => item.ReviewRounds).Include(item => item.DecisionRounds).AsSplitQuery()
            .Where(item => item.CauseId == causeId && item.TaskId != null && taskIds.Contains(item.TaskId.Value) && (isByRule || item.RuleId != null)).OrderByDescending(item => item.Id).ToListAsync(cancellationToken);
        return items.DistinctBy(item => (item.RecipientId, item.TaskId)).ToDictionary(item => (item.RecipientId, item.TaskId));
    }

    /// <summary>The tasks whose earlier items the open change may take over or take back.</summary>
    private long[] TaskIdsOf(IReadOnlyList<ToldTogether> told) => told.Where(together => together.IsReducible).Select(together => together.Leading.TaskId).OfType<long>().Union(_movedOn).ToArray();

    /// <summary>Drops what a change that was never saved left behind.</summary>
    private void DropOfOtherChange()
    {
        Guid? open = db.ChangeId();
        if (open == _transactionId)
            return;

        _gathered.Clear();
        _movedOn.Clear();
        _earlierCauseId = null;
        _transactionId = open;
    }

    private sealed record Told(Notice Notice, Person Recipient)
    {
        /// <summary>Whether it gives way to another notice about its task that asks more.</summary>
        public bool IsReducible => Notice is { TaskId: not null, IsReminder: false } && !NoticeFacts.Of(Notice.Kind).ShouldStandAlone;
    }

    /// <summary>What the open change tells one person in one row, what asks most of them first.</summary>
    private sealed record ToldTogether(Person Recipient, IReadOnlyList<Notice> Notices, bool IsReducible)
    {
        public Notice Leading => Notices[0];

        /// <summary>The notices in an item of their own, of the change <paramref name="causeId" /> names.</summary>
        public DeliveredNotice ToNew(Guid? causeId)
        {
            DeliveredNotice delivered = DeliveredNotice.Of(Recipient, Notices);
            if (IsReducible)
                delivered.Item.CauseId = causeId;

            return delivered;
        }

        /// <summary>The notices in <paramref name="item" />, which tells the first of them already.</summary>
        public DeliveredNotice On(InboxItem item) => new(Leading, Recipient, item, Notices.Skip(1).Select(notice => InboxItem.Behind(item, notice)).ToList());
    }
}
