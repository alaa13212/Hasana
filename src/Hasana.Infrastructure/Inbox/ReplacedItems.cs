using Hasana.Application.Inbox;
using Hasana.Domain.Inbox;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Inbox;

internal sealed class ReplacedItems(HasanaDbContext db) : IReplacedItems
{
    public async Task<long[]> FindIdsAsync(IReadOnlyList<PersonalNotice> told, CancellationToken cancellationToken)
    {
        List<PersonalNotice> repeating = told.Where(notice => NoticeSuccession.KindsReplacedBy(notice.Notice.Kind).Count > 0).ToList();
        if (repeating.Count == 0)
            return [];

        long[] recipientIds = repeating.Select(notice => notice.RecipientId).Distinct().ToArray();
        NoticeKind[] kinds = repeating.SelectMany(notice => NoticeSuccession.KindsReplacedBy(notice.Notice.Kind)).Distinct().ToArray();
        long[] taskIds = repeating.Select(notice => notice.Notice.TaskId).OfType<long>().Distinct().ToArray();
        long[] projectIds = repeating.Where(notice => notice.Notice.TaskId is null).Select(notice => notice.Notice.ProjectId).OfType<long>().Distinct().ToArray();
        long[] ruleIds = repeating.Where(notice => NoticeFacts.Of(notice.Notice.Kind).Subject == InboxSubject.Rule).Select(notice => notice.Notice.RuleId).OfType<long>().Distinct().ToArray();
        long[] goalIds = repeating.Select(notice => notice.Notice.GoalId).OfType<long>().Distinct().ToArray();
        return await db.InboxItems.Where(item => recipientIds.Contains(item.RecipientId) && kinds.Contains(item.Kind) && item.ArchivedAt == null && item.InFrontId == null)
            .Where(item => taskIds.Contains(item.TaskId!.Value) || projectIds.Contains(item.ProjectId!.Value) || goalIds.Contains(item.GoalId!.Value) || ruleIds.Contains(item.RuleId!.Value))
            .Select(item => item.Id).ToArrayAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<DeliveredNotice>> PlaceAsync(IReadOnlyList<DeliveredNotice> delivered, long[] heldIds, CancellationToken cancellationToken)
    {
        List<DeliveredNotice> kept = delivered.Where((notice, index) => !delivered.Skip(index + 1).Any(later => NoticeSuccession.IsReplacedBy(notice.Item, later.Item))).ToList();
        if (heldIds.Length == 0)
            return kept;

        List<InboxItem> held = await db.InboxItems.Include(item => item.ReviewRounds).Include(item => item.DecisionRounds).AsSplitQuery()
            .Where(item => heldIds.Contains(item.Id) && item.ArchivedAt == null).OrderByDescending(item => item.CreatedAt).ThenByDescending(item => item.Id).ToListAsync(cancellationToken);
        List<DeliveredNotice> placed = [];
        foreach (DeliveredNotice notice in kept)
        {
            List<InboxItem> earlier = held.Where(item => item != notice.Item && NoticeSuccession.IsReplacedBy(item, notice.Item)).ToList();
            held.RemoveAll(earlier.Contains);
            foreach (InboxItem item in held.Where(item => item != notice.Item))
                NoticeSuccession.TakeOverRounds(item, notice.Item);

            bool isTakingOver = notice.Item.Id == 0 && earlier.Count > 0;
            placed.Add(isTakingOver ? notice.In(earlier[0]) : notice);
            db.InboxItems.RemoveRange(earlier.Skip(isTakingOver ? 1 : 0));
        }

        return placed;
    }
}
