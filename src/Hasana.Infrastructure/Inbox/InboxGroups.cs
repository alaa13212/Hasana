using Hasana.Application.Inbox;
using Hasana.Application.Visibility;
using Hasana.Domain.Calendar;
using Hasana.Domain.Inbox;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Inbox;

internal sealed class InboxGroups(HasanaDbContext db, IVisibility visibility, IInboxItemReader items, TimeProvider clock) : IInboxGroups
{
    public async Task<IReadOnlyList<DeliveredNotice>> PlaceAsync(IReadOnlyList<DeliveredNotice> delivered, CancellationToken cancellationToken)
    {
        List<InboxItem> grouping = delivered.Select(notice => notice.Item).Where(item => NoticeFacts.Of(item.Kind).CanGroup).ToList();
        if (grouping.Count == 0)
            return delivered;

        Dictionary<InboxItem, InboxGroupKey> keys = await ReadKeysAsync(grouping, cancellationToken);
        Dictionary<GroupOwner, GroupStanding> groups = await ReadLatestAsync(keys, cancellationToken);
        Dictionary<(GroupOwner, long?), InboxItem> told = await ReadToldAsync(grouping, groups, cancellationToken);
        List<DeliveredNotice> placed = [];
        foreach (DeliveredNotice notice in delivered)
        {
            if (!keys.TryGetValue(notice.Item, out InboxGroupKey key))
            {
                placed.Add(notice);
                continue;
            }

            GroupOwner owner = new(notice.Recipient.Id, key.ToString());
            GroupStanding? latest = groups.GetValueOrDefault(owner);
            int number = latest is null ? 0 : latest.IsOpen ? latest.Number : latest.Number + 1;
            InboxItem? earlier = told.GetValueOrDefault((owner, notice.Item.TaskId));
            DeliveredNotice shown = notice;
            if (earlier is not null && earlier != notice.Item)
            {
                if (notice.Item.Id == 0)
                    shown = notice.In(earlier);
                else
                    earlier.LeaveGroup();
            }

            shown.Item.JoinGroup(key, number);
            placed.Add(shown);
        }

        return placed;
    }

    private async Task<Dictionary<InboxItem, InboxGroupKey>> ReadKeysAsync(IReadOnlyList<InboxItem> grouping, CancellationToken cancellationToken)
    {
        WorkingCalendar? calendar = await db.FindCalendarAsync(clock, cancellationToken);
        long[] ruleIds = grouping.Select(item => item.RuleId).OfType<long>().Distinct().ToArray();
        Dictionary<long, long> projects = ruleIds.Length == 0
            ? []
            : await db.Rules.IgnoreQueryFilters().Where(rule => ruleIds.Contains(rule.Id)).ToDictionaryAsync(rule => rule.Id, rule => rule.ProjectId, cancellationToken);
        return grouping.ToDictionary(item => item, item => new InboxGroupKey(item, item.RuleId is { } ruleId ? projects[ruleId] : null,
            calendar?.DayOf(item.CreatedAt) ?? DateOnly.FromDateTime(item.CreatedAt.UtcDateTime)));
    }

    /// <summary>The newest group of each recipient and key, and whether it still takes arrivals.</summary>
    private async Task<Dictionary<GroupOwner, GroupStanding>> ReadLatestAsync(Dictionary<InboxItem, InboxGroupKey> keys, CancellationToken cancellationToken)
    {
        long[] recipientIds = keys.Keys.Select(item => item.RecipientId).Distinct().ToArray();
        string[] groupKeys = keys.Values.Select(key => key.ToString()).Distinct().ToArray();
        List<GroupStanding> found = await db.InboxItems.Where(item => recipientIds.Contains(item.RecipientId) && item.GroupKey != null && groupKeys.Contains(item.GroupKey))
            .GroupBy(item => new { item.RecipientId, item.GroupKey, item.GroupNumber })
            .Select(group => new GroupStanding(group.Key.RecipientId, group.Key.GroupKey!, group.Key.GroupNumber, group.Any(item => item.SeenAt == null && !item.IsGroupClosed),
                group.Any(item => item.SeenAt != null || item.IsGroupClosed)))
            .ToListAsync(cancellationToken);
        Dictionary<GroupOwner, GroupStanding> latest = found.GroupBy(group => group.Owner).ToDictionary(groups => groups.Key, groups => groups.MaxBy(group => group.Number)!);
        await CloseHiddenAsync(latest, cancellationToken);
        return latest;
    }

    /// <summary>Closes those of <paramref name="latest" /> that are New only for items their recipient no longer reads.</summary>
    private async Task CloseHiddenAsync(Dictionary<GroupOwner, GroupStanding> latest, CancellationToken cancellationToken)
    {
        ILookup<long, GroupStanding> doubtful = latest.Values.Where(group => group is { IsOpen: true, HasSettled: true }).ToLookup(group => group.RecipientId);
        if (doubtful.Count == 0)
            return;

        foreach (ReadScope scope in await visibility.GetScopesOfAsync(doubtful.Select(groups => groups.Key).ToArray(), cancellationToken))
        {
            string[] groupKeys = doubtful[scope.PersonId].Select(group => group.Key).ToArray();
            var shown = (await items.ReadableBy(scope).Where(item => item.GroupKey != null && groupKeys.Contains(item.GroupKey) && item.SeenAt == null && !item.IsGroupClosed)
                .Select(item => new { item.GroupKey, item.GroupNumber }).Distinct().ToListAsync(cancellationToken)).ToHashSet();
            foreach (GroupStanding group in doubtful[scope.PersonId].Where(group => !shown.Contains(new { GroupKey = (string?)group.Key, GroupNumber = group.Number })))
                latest[group.Owner] = group with { IsOpen = false };
        }
    }

    /// <summary>The items of the open ones of <paramref name="groups" /> about a task that <paramref name="grouping" /> tells of again, held against other changes.</summary>
    private async Task<Dictionary<(GroupOwner, long?), InboxItem>> ReadToldAsync(IReadOnlyList<InboxItem> grouping, Dictionary<GroupOwner, GroupStanding> groups, CancellationToken cancellationToken)
    {
        List<GroupStanding> open = groups.Values.Where(group => group.IsOpen).ToList();
        if (open.Count == 0)
            return [];

        long[] recipientIds = open.Select(group => group.RecipientId).Distinct().ToArray();
        string[] groupKeys = open.Select(group => group.Key).Distinct().ToArray();
        long[] taskIds = grouping.Select(item => item.TaskId).OfType<long>().Distinct().ToArray();
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM inbox_items WHERE recipient_id = ANY({recipientIds}) AND group_key = ANY({groupKeys}) AND task_id = ANY({taskIds}) ORDER BY id FOR NO KEY UPDATE",
            cancellationToken);
        List<InboxItem> told = await db.InboxItems.Include(item => item.ReviewRounds).Include(item => item.DecisionRounds).AsSplitQuery()
            .Where(item => recipientIds.Contains(item.RecipientId) && groupKeys.Contains(item.GroupKey!) && taskIds.Contains(item.TaskId!.Value) && !item.IsGroupClosed)
            .OrderByDescending(item => item.Id).ToListAsync(cancellationToken);
        return told.Where(item => item.GroupKey is { } key && groups.TryGetValue(new GroupOwner(item.RecipientId, key), out GroupStanding? group) && group.IsOpen && group.Number == item.GroupNumber)
            .GroupBy(item => (new GroupOwner(item.RecipientId, item.GroupKey!), item.TaskId)).ToDictionary(same => same.Key, same => same.First());
    }

    /// <summary>A recipient and the key of groups of theirs.</summary>
    private readonly record struct GroupOwner(long RecipientId, string Key);

    /// <summary>One group: whether it is New and takes arrivals, and whether some of its items were seen or put away.</summary>
    private sealed record GroupStanding(long RecipientId, string Key, int Number, bool IsOpen, bool HasSettled)
    {
        public GroupOwner Owner => new(RecipientId, Key);
    }
}
