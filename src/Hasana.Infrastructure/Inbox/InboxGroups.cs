using Hasana.Application.Inbox;
using Hasana.Application.Visibility;
using Hasana.Domain.Calendar;
using Hasana.Domain.Inbox;
using Hasana.Domain.Rules;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Inbox;

internal sealed class InboxGroups(HasanaDbContext db, IVisibility visibility, IInboxItemReader items, TimeProvider clock) : IInboxGroups
{
    public async Task<IReadOnlyDictionary<PersonalNotice, InboxGroupKey>> ReadKeysAsync(IReadOnlyList<PersonalNotice> told, CancellationToken cancellationToken)
    {
        List<PersonalNotice> grouping = told.Where(notice => NoticeFacts.Of(notice.Notice.Kind).CanGroup).Distinct().ToList();
        if (grouping.Count == 0)
            return new Dictionary<PersonalNotice, InboxGroupKey>();

        WorkingCalendar? calendar = await db.FindCalendarAsync(clock, cancellationToken);
        long[] ruleIds = grouping.Select(notice => notice.Notice.RuleId).OfType<long>().Distinct().ToArray();
        Dictionary<long, RuleHolder> holders = ruleIds.Length == 0
            ? []
            : await db.Rules.IgnoreQueryFilters().Where(rule => ruleIds.Contains(rule.Id)).Select(rule => new { rule.Id, rule.ProjectId, rule.TeamId, rule.PersonId }).ToDictionaryAsync(rule => rule.Id, rule => new RuleHolder(rule.ProjectId, rule.TeamId, rule.PersonId), cancellationToken);
        return grouping.ToDictionary(notice => notice, notice => new InboxGroupKey(InboxItem.Of(notice.Notice, notice.RecipientId), notice.Notice.RuleId is { } ruleId ? holders[ruleId] : null,
            calendar?.DayOf(notice.Notice.At) ?? DateOnly.FromDateTime(notice.Notice.At.UtcDateTime)));
    }

    public async Task<IReadOnlyList<DeliveredNotice>> PlaceAsync(IReadOnlyList<DeliveredNotice> delivered, IReadOnlyDictionary<PersonalNotice, InboxGroupKey> keys, CancellationToken cancellationToken)
    {
        if (keys.Count == 0)
            return delivered;

        Dictionary<GroupOwner, GroupPlace> places = await ReadPlacesAsync(keys, cancellationToken);
        Dictionary<ToldTask, InboxItem> told = await ReadToldAsync(delivered, places, cancellationToken);
        List<DeliveredNotice> placed = [];
        foreach (DeliveredNotice notice in delivered)
        {
            if (!keys.TryGetValue(new PersonalNotice(notice.Notice, notice.Recipient.Id), out InboxGroupKey key))
            {
                placed.Add(notice);
                continue;
            }

            GroupOwner owner = new(notice.Recipient.Id, key.ToString());
            InboxItem? earlier = told.GetValueOrDefault(new ToldTask(owner, notice.Item.TaskId));
            DeliveredNotice shown = notice;
            if (earlier is not null && earlier != notice.Item)
            {
                if (notice.Item.Id == 0)
                    shown = notice.In(earlier);
                else
                    earlier.LeaveGroup();
            }

            shown.Item.JoinGroup(key, places.GetValueOrDefault(owner).Number);
            placed.Add(shown);
        }

        return placed;
    }

    /// <summary>Where an arrival goes for each recipient and key that has groups: the newest that is New and takes arrivals, else one after them all.</summary>
    private async Task<Dictionary<GroupOwner, GroupPlace>> ReadPlacesAsync(IReadOnlyDictionary<PersonalNotice, InboxGroupKey> keys, CancellationToken cancellationToken)
    {
        long[] recipientIds = keys.Keys.Select(notice => notice.RecipientId).Distinct().ToArray();
        string[] groupKeys = keys.Values.Select(key => key.ToString()).Distinct().ToArray();
        List<GroupStanding> groups = await db.InboxItems.Where(item => recipientIds.Contains(item.RecipientId) && item.GroupKey != null && groupKeys.Contains(item.GroupKey))
            .GroupBy(item => new { item.RecipientId, item.GroupKey, item.GroupNumber })
            .Select(group => new GroupStanding(group.Key.RecipientId, group.Key.GroupKey!, group.Key.GroupNumber, group.Any(item => item.SeenAt == null && !item.IsGroupClosed),
                group.Any(item => item.SeenAt != null || item.IsGroupClosed)))
            .ToListAsync(cancellationToken);
        HashSet<ShownGroup> shown = await ReadShownAsync(groups.Where(group => group.IsInDoubt).ToList(), cancellationToken);
        return groups.GroupBy(group => new GroupOwner(group.RecipientId, group.Key)).ToDictionary(same => same.Key, same =>
        {
            int? open = same.Where(group => group.IsOpen && (!group.IsInDoubt || shown.Contains(new ShownGroup(group.RecipientId, group.Key, group.Number)))).Max(group => (int?)group.Number);
            return new GroupPlace(open ?? same.Max(group => group.Number) + 1, open is not null);
        });
    }

    /// <summary>Those of <paramref name="doubtful" /> that are New for an item their recipient reads.</summary>
    private async Task<HashSet<ShownGroup>> ReadShownAsync(IReadOnlyList<GroupStanding> doubtful, CancellationToken cancellationToken)
    {
        if (doubtful.Count == 0)
            return [];

        string[] groupKeys = doubtful.Select(group => group.Key).Distinct().ToArray();
        IReadOnlyList<ReadScope> scopes = await visibility.GetScopesOfAsync(doubtful.Select(group => group.RecipientId).Distinct().ToArray(), cancellationToken);
        IQueryable<InboxItem> readable = scopes.Select(items.ReadableBy).Select(own => own.Where(item => item.GroupKey != null && groupKeys.Contains(item.GroupKey) && item.SeenAt == null && !item.IsGroupClosed))
            .Aggregate((all, one) => all.Concat(one));
        var shown = await readable.Select(item => new { item.RecipientId, item.GroupKey, item.GroupNumber }).Distinct().ToListAsync(cancellationToken);
        return shown.Select(group => new ShownGroup(group.RecipientId, group.GroupKey!, group.GroupNumber)).ToHashSet();
    }

    /// <summary>The items in the open ones of <paramref name="places" /> about a task that <paramref name="delivered" /> tells of again.</summary>
    private async Task<Dictionary<ToldTask, InboxItem>> ReadToldAsync(IReadOnlyList<DeliveredNotice> delivered, Dictionary<GroupOwner, GroupPlace> places, CancellationToken cancellationToken)
    {
        List<GroupOwner> open = places.Where(place => place.Value.IsOpen).Select(place => place.Key).ToList();
        if (open.Count == 0)
            return [];

        long[] recipientIds = open.Select(owner => owner.RecipientId).Distinct().ToArray();
        string[] groupKeys = open.Select(owner => owner.Key).Distinct().ToArray();
        long[] taskIds = delivered.Select(notice => notice.Item.TaskId).OfType<long>().Distinct().ToArray();
        List<InboxItem> told = await db.InboxItems.Include(item => item.ReviewRounds).Include(item => item.DecisionRounds).AsSplitQuery()
            .Where(item => recipientIds.Contains(item.RecipientId) && groupKeys.Contains(item.GroupKey!) && taskIds.Contains(item.TaskId!.Value) && !item.IsGroupClosed)
            .OrderByDescending(item => item.Id).ToListAsync(cancellationToken);
        return told.Where(item => item.GroupKey is { } key && places.TryGetValue(new GroupOwner(item.RecipientId, key), out GroupPlace place) && place.IsOpen && place.Number == item.GroupNumber)
            .GroupBy(item => new ToldTask(new GroupOwner(item.RecipientId, item.GroupKey!), item.TaskId)).ToDictionary(same => same.Key, same => same.First());
    }

    /// <summary>A recipient and the key of groups of theirs.</summary>
    private readonly record struct GroupOwner(long RecipientId, string Key);

    /// <summary>The number of the group an arrival goes to, and whether that group is there already.</summary>
    private readonly record struct GroupPlace(int Number, bool IsOpen);

    /// <summary>One group: whether it is New and takes arrivals, and whether some of its items were seen or put away.</summary>
    private sealed record GroupStanding(long RecipientId, string Key, int Number, bool IsOpen, bool HasSettled)
    {
        /// <summary>Whether what is New in the group may be only what its recipient no longer reads.</summary>
        public bool IsInDoubt => IsOpen && HasSettled;
    }

    /// <summary>A group its recipient sees as New.</summary>
    // ReSharper disable once NotAccessedPositionalProperty.Local -- comparing two keys reads it.
    private sealed record ShownGroup(long RecipientId, string Key, int Number);

    /// <summary>A task that groups of one recipient and key tell of.</summary>
    // ReSharper disable once NotAccessedPositionalProperty.Local -- comparing two keys reads it.
    private readonly record struct ToldTask(GroupOwner Owner, long? TaskId);
}
