using Hasana.Domain.Inbox;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Appreciations;

internal sealed class AppreciationNotices(HasanaDbContext db, TimeProvider clock) : IAppreciationNotices
{
    /// <summary>How long one giver makes an item New only once.</summary>
    private static readonly TimeSpan NEWS_PERIOD = TimeSpan.FromDays(1);

    public async Task TellAsync(Appreciation given, CancellationToken cancellationToken)
    {
        if (given.ThankedPersonId is not { } recipientId || !await db.People.AnyAsync(person => person.Id == recipientId && person.DeactivatedAt == null, cancellationToken))
            return;

        InboxItem? item = await HoldAsync(new ThankedPerson(given.TaskId, recipientId), cancellationToken);
        bool isNews = await RecordNewsAsync(given, recipientId, cancellationToken);
        if (item is null)
        {
            Notice notice = new() { Kind = NoticeKind.Appreciated, ActorId = given.PersonId, TaskId = given.TaskId, AssigneeId = recipientId, At = given.GivenAt };
            item = InboxItem.Of(notice, recipientId);
            if (!isNews)
                item.MarkSeen(given.GivenAt);

            db.InboxItems.Add(item);
            return;
        }

        item.ActorId = given.PersonId;
        if (isNews)
            item.RenewUnlessSnoozed(given.GivenAt);
    }

    public async Task WithdrawAsync(Appreciation takenBack, CancellationToken cancellationToken)
    {
        if (takenBack.ThankedPersonId is not { } recipientId || await HoldAsync(new ThankedPerson(takenBack.TaskId, recipientId), cancellationToken) is not { } item)
            return;

        if (item is { IsNew: true, ArchivedAt: null, SnoozedUntil: null })
        {
            db.AppreciationNews.RemoveRange(await db.AppreciationNews
                .Where(news => news.TaskId == takenBack.TaskId && news.GiverId == takenBack.PersonId && news.RecipientId == recipientId && news.ToldAt == item.CreatedAt).ToListAsync(cancellationToken));
        }

        long? newestGiverId = await db.Appreciations.Where(other => other.TaskId == takenBack.TaskId && other.ThankedPersonId == recipientId && other.PersonId != takenBack.PersonId)
            .OrderByDescending(other => other.GivenAt).ThenByDescending(other => other.PersonId).Select(other => (long?)other.PersonId).FirstOrDefaultAsync(cancellationToken);
        if (newestGiverId is null)
            db.InboxItems.Remove(item);
        else
            item.ActorId = newestGiverId;
    }

    public async Task MarkSeenAsync(ThankedPerson thanked, CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        if (await HoldAsync(thanked, cancellationToken) is { } item && !item.IsSnoozedAt(now))
            item.MarkSeen(now);
    }

    public Task<bool> IsNewAsync(ThankedPerson thanked, CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        return ItemOf(thanked).AnyAsync(item => item.SeenAt == null && (item.ArchivedAt != null || item.SnoozedUntil == null || item.SnoozedUntil <= now), cancellationToken);
    }

    public async Task<IReadOnlyDictionary<long, AppreciationGivers>> ReadGiversAsync(IReadOnlyList<InboxItem> items, CancellationToken cancellationToken)
    {
        long[] itemIds = items.Where(item => item.Kind == NoticeKind.Appreciated).Select(item => item.Id).ToArray();
        if (itemIds.Length == 0)
            return new Dictionary<long, AppreciationGivers>();

        var given = await db.InboxItems.Where(item => itemIds.Contains(item.Id)).Select(item => new
        {
            item.Id,
            Newest = db.Appreciations.Where(appreciation => appreciation.TaskId == item.TaskId && appreciation.ThankedPersonId == item.RecipientId)
                .OrderByDescending(appreciation => appreciation.GivenAt).ThenByDescending(appreciation => appreciation.PersonId).Take(AppreciationGivers.MOST_NAMED)
                .Select(appreciation => appreciation.Person.Name).ToList(),
            Count = db.Appreciations.Count(appreciation => appreciation.TaskId == item.TaskId && appreciation.ThankedPersonId == item.RecipientId),
        }).ToListAsync(cancellationToken);
        return given.Where(item => item.Count > 0).ToDictionary(item => item.Id, item => AppreciationGivers.Of(item.Newest, item.Count));
    }

    /// <summary>Notes that <paramref name="given" /> makes the item of the person with <paramref name="recipientId" /> New; false, noting nothing, when its giver did so within a day before.</summary>
    private async Task<bool> RecordNewsAsync(Appreciation given, long recipientId, CancellationToken cancellationToken)
    {
        AppreciationNews? last = await db.AppreciationNews.SingleOrDefaultAsync(news => news.TaskId == given.TaskId && news.GiverId == given.PersonId && news.RecipientId == recipientId, cancellationToken);
        if (last is null)
        {
            db.AppreciationNews.Add(new AppreciationNews { TaskId = given.TaskId, GiverId = given.PersonId, RecipientId = recipientId, ToldAt = given.GivenAt });
            return true;
        }

        if (given.GivenAt < last.ToldAt + NEWS_PERIOD)
            return false;

        last.ToldAt = given.GivenAt;
        return true;
    }

    /// <summary>The item of <paramref name="thanked" />, held until the open change ends; null when there is none.</summary>
    private async Task<InboxItem?> HoldAsync(ThankedPerson thanked, CancellationToken cancellationToken)
    {
        await db.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM inbox_items WHERE recipient_id = {thanked.PersonId} AND task_id = {thanked.TaskId} AND kind = {nameof(NoticeKind.Appreciated)} FOR NO KEY UPDATE", cancellationToken);
        return await ItemOf(thanked).SingleOrDefaultAsync(cancellationToken);
    }

    private IQueryable<InboxItem> ItemOf(ThankedPerson thanked) =>
        db.InboxItems.Where(item => item.RecipientId == thanked.PersonId && item.TaskId == thanked.TaskId && item.Kind == NoticeKind.Appreciated);
}
