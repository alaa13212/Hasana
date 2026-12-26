using Hasana.Application.Likes;
using Hasana.Application.SignIn;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Likes;

internal sealed class GivenLikes(HasanaDbContext db, ICurrentSession session) : IGivenLikes
{
    public Task<IReadOnlyDictionary<long, LikesView>> ReadOfTasksAsync(IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken) =>
        ReadAsync(taskIds, db.TaskLikes.Where(like => taskIds.Contains(like.TaskId)).Select(like => new GivenLike(like.TaskId, like.PersonId, like.Person.Name)), cancellationToken);

    public Task<IReadOnlyDictionary<long, LikesView>> ReadOfCommentsAsync(IReadOnlyCollection<long> commentIds, CancellationToken cancellationToken) =>
        ReadAsync(commentIds, db.CommentLikes.Where(like => commentIds.Contains(like.CommentId)).Select(like => new GivenLike(like.CommentId, like.PersonId, like.Person.Name)),
            cancellationToken);

    public Task<LikesView> ReadOfStatusUpdateAsync(long statusUpdateId, CancellationToken cancellationToken) =>
        ReadOfOneAsync(statusUpdateId, db.StatusUpdateLikes.Where(like => like.StatusUpdateId == statusUpdateId).Select(like => new GivenLike(like.StatusUpdateId, like.PersonId, like.Person.Name)), cancellationToken);

    public Task<LikesView> ReadOfGoalStatusUpdateAsync(long statusUpdateId, CancellationToken cancellationToken) =>
        ReadOfOneAsync(statusUpdateId, db.GoalStatusUpdateLikes.Where(like => like.StatusUpdateId == statusUpdateId).Select(like => new GivenLike(like.StatusUpdateId, like.PersonId, like.Person.Name)), cancellationToken);

    public async Task MergeAsync(MergeChange merge, CancellationToken cancellationToken)
    {
        (long duplicateId, long originalId) = (merge.TaskId, merge.OriginalId);
        List<long> passedOn = await db.TaskLikes
            .Where(like => like.TaskId == duplicateId && !db.TaskLikes.Any(own => own.TaskId == originalId && own.PersonId == like.PersonId))
            .Select(like => like.PersonId)
            .ToListAsync(cancellationToken);
        db.TaskLikes.AddRange(passedOn.Select(personId => new TaskLike { TaskId = originalId, PersonId = personId }));
        merge.AddedLikePersonIds = [.. passedOn];
    }

    public async Task UndoMergeAsync(MergeChange merge, CancellationToken cancellationToken) =>
        db.TaskLikes.RemoveRange(await db.TaskLikes.Where(like => like.TaskId == merge.OriginalId && merge.AddedLikePersonIds.Contains(like.PersonId)).ToListAsync(cancellationToken));

    private async Task<LikesView> ReadOfOneAsync(long itemId, IQueryable<GivenLike> given, CancellationToken cancellationToken) => (await ReadAsync([itemId], given, cancellationToken))[itemId];

    /// <summary>The Likes among <paramref name="given" /> of each of <paramref name="itemIds" />.</summary>
    private async Task<IReadOnlyDictionary<long, LikesView>> ReadAsync(IReadOnlyCollection<long> itemIds, IQueryable<GivenLike> given, CancellationToken cancellationToken)
    {
        ILookup<long, GivenLike> byItem = (itemIds.Count == 0 ? [] : await given.ToListAsync(cancellationToken)).ToLookup(like => like.ItemId);
        return itemIds.Distinct().ToDictionary(id => id, id => LikesView.Of(byItem[id], session.PersonId));
    }
}
