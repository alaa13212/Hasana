using System.Linq.Expressions;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Refusals;
using Hasana.Domain.Comments;
using Hasana.Domain.Deletion;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Deletion;

/// <summary>What restoring, purging and finding expired ones do alike for deleted comments, whatever they are written on.</summary>
/// <typeparam name="TComment">The comments, on tasks or on Status updates.</typeparam>
internal abstract class CommentDeletionsBase<TComment> where TComment : DeletableBase, IWrittenComment
{
    /// <summary>Every comment of the kind, deleted or not.</summary>
    protected abstract IQueryable<TComment> Rows { get; }

    /// <summary>The id of the place a comment's changes hold: its task or its project.</summary>
    protected abstract Expression<Func<TComment, long>> PlaceOf { get; }

    public async Task RestoreAsync(long id, CancellationToken cancellationToken)
    {
        long placeId = await PlaceIdOfAsync(Rows.Where(comment => comment.Id == id && comment.DeletedAt != null), cancellationToken) ?? throw new RefusedException(Refusal.UnknownDeletedItem);
        await HoldAsync(placeId, async () =>
        {
            TComment comment = await FindDeletedAsync(id, cancellationToken) ?? throw new RefusedException(Refusal.UnknownDeletedItem);
            if (!await PlaceStandsAsync(placeId, cancellationToken))
                throw new RefusedException(Refusal.DeletedWithin);

            comment.Restore();
            await TellRestoredAsync(comment, cancellationToken);
        }, cancellationToken);
    }

    public async Task<bool> PurgeAsync(PurgeTarget target, CancellationToken cancellationToken)
    {
        long id = target.Id;
        if (await PlaceIdOfAsync(Rows.Where(comment => comment.Id == id), cancellationToken) is not { } placeId)
            return false;

        bool isPurged = false;
        await HoldAsync(placeId, async () =>
        {
            IQueryable<TComment> rows = Rows.Where(comment => comment.Id == id && comment.DeletedAt != null && (target.OlderThan == null || comment.DeletedAt <= target.OlderThan));
            isPurged = await rows.AnyAsync(cancellationToken);
            if (isPurged)
                await DeleteAsync(new PurgedComment<TComment>(id, rows, LiveItemOf(placeId)), cancellationToken);
        }, cancellationToken);
        return isPurged;
    }

    public async Task<IReadOnlyList<long>> ExpiredAsync(DateTimeOffset cutOff, CancellationToken cancellationToken) =>
        await Rows.Where(comment => comment.DeletedAt <= cutOff).Select(comment => comment.Id).ToListAsync(cancellationToken);

    /// <summary>Runs <paramref name="decide" /> while the place with <paramref name="placeId" /> is held.</summary>
    protected abstract Task HoldAsync(long placeId, Func<Task> decide, CancellationToken cancellationToken);

    /// <summary>Whether the place with <paramref name="placeId" /> still stands, so a comment on it can come back.</summary>
    protected abstract Task<bool> PlaceStandsAsync(long placeId, CancellationToken cancellationToken);

    /// <summary>Has what told of <paramref name="comment" /> tell of it again, now that it is restored, while its place is held.</summary>
    protected virtual Task TellRestoredAsync(TComment comment, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>What watches the place with <paramref name="placeId" />.</summary>
    protected abstract LiveItem LiveItemOf(long placeId);

    /// <summary>The deleted comment with <paramref name="id" />, tracked with what its live updates need; null for none.</summary>
    protected virtual Task<TComment?> FindDeletedAsync(long id, CancellationToken cancellationToken) =>
        Rows.SingleOrDefaultAsync(comment => comment.Id == id && comment.DeletedAt != null, cancellationToken);

    /// <summary>Deletes the purged comment's rows for good.</summary>
    protected abstract Task DeleteAsync(PurgedComment<TComment> purged, CancellationToken cancellationToken);

    private Task<long?> PlaceIdOfAsync(IQueryable<TComment> rows, CancellationToken cancellationToken) =>
        rows.Select(PlaceOf).Select(placeId => (long?)placeId).SingleOrDefaultAsync(cancellationToken);
}
