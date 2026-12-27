using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Dependencies;
using Hasana.Infrastructure.Likes;
using Hasana.Infrastructure.MyWork;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

/// <summary>Gives a merged duplicate back what the merge moved to the original; the rights are checked with the status of the same token.</summary>
internal sealed class MergeChangeUndoPart(HasanaDbContext db, IRelatedTaskLinks relatedTasks, IGivenLikes likes, IDependencyLinks dependencies, IMyTaskPlaces places) : ITaskUndoPart
{
    public TaskUndoOrder UndoOrder => TaskUndoOrder.Merge;

    public async Task<UndoPartInfo?> FindAsync(Guid token, CancellationToken cancellationToken)
    {
        MergeChange? change = await db.MergeChanges.AsNoTracking().SingleOrDefaultAsync(item => item.Token == token, cancellationToken);
        return change is null ? null : new UndoPartInfo(change.ActorId, change.ExpiresAt, change.InvolvedTaskIds) { CauseId = change.CauseId };
    }

    public async Task UndoAsync(Guid token, CancellationToken cancellationToken)
    {
        if (await FindTrackedAsync(token, cancellationToken) is not { } change)
            return;

        await relatedTasks.UndoMergeAsync(change, cancellationToken);
        await likes.UndoMergeAsync(change, cancellationToken);
        await dependencies.MoveBackAsync(change, cancellationToken);
        await places.PutBackAsync(change.MovedPlaces, cancellationToken);
        db.TaskActivities.RemoveRange(await db.TaskActivities.Where(entry => change.ActivityIds.Contains(entry.Id)).ToListAsync(cancellationToken));
        db.MergeChanges.Remove(change);
    }

    public Task SendHeldAsync(Guid token, CancellationToken cancellationToken) => Task.CompletedTask;

    public async Task ExpireAsync(Guid token, CancellationToken cancellationToken)
    {
        if (await FindTrackedAsync(token, cancellationToken) is { } change)
            db.MergeChanges.Remove(change);
    }

    private Task<MergeChange?> FindTrackedAsync(Guid token, CancellationToken cancellationToken) =>
        db.MergeChanges.SingleOrDefaultAsync(item => item.Token == token, cancellationToken);
}
