using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.MyWork;

internal sealed class MyTaskPlaces(HasanaDbContext db, TimeProvider clock) : IMyTaskPlaces
{
    public async Task BringBackAsync(TaskItem task, CancellationToken cancellationToken)
    {
        if (task.AssigneeId is not { } personId)
            return;

        if (await HoldIfDependentAsync(task.Id, cancellationToken)
            && await db.Dependencies.Where(Dependency.IS_HOLDING).AnyAsync(link => link.BlockedTaskId == task.Id, cancellationToken))
            return;

        await db.HoldPersonSharedAsync(personId, cancellationToken);
        MyTaskPlace? place = await db.MyTaskPlaces.FindAsync([personId, task.Id], cancellationToken);
        if (place is null)
            db.MyTaskPlaces.Add(place = new MyTaskPlace { PersonId = personId, TaskId = task.Id });

        place.Rank = MyTaskPlace.RankOf(clock.GetUtcNow());
        place.IsBack = true;
    }

    public async Task ArrangeAsync(Arrangement arrangement, CancellationToken cancellationToken)
    {
        Dictionary<long, MyTaskPlace> places = await db.MyTaskPlaces.Where(place => place.PersonId == arrangement.PersonId && place.Task.ClosedAt == null)
            .ToDictionaryAsync(place => place.TaskId, cancellationToken);
        long top = MyTaskPlace.RankOf(clock.GetUtcNow());
        foreach ((int index, long taskId) in arrangement.TaskIds.Index())
        {
            if (!places.TryGetValue(taskId, out MyTaskPlace? place))
                db.MyTaskPlaces.Add(place = new MyTaskPlace { PersonId = arrangement.PersonId, TaskId = taskId });

            place.Rank = top + index;
            place.IsBack = arrangement.Back.Contains(taskId);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task ForgetBackAsync(TaskItem task, CancellationToken cancellationToken)
    {
        if (task.AssigneeId is not { } personId)
            return;

        await HoldIfDependentAsync(task.Id, cancellationToken);
        await db.HoldPersonSharedAsync(personId, cancellationToken);
        if (await db.MyTaskPlaces.FindAsync([personId, task.Id], cancellationToken) is { } place)
            place.IsBack = false;
    }

    /// <summary>
    ///     Keeps a task that has a finish to start blocking task apart from the closing of one until the open transaction ends, and answers
    ///     whether it has one.
    /// </summary>
    private async Task<bool> HoldIfDependentAsync(long taskId, CancellationToken cancellationToken)
    {
        if (!await db.Dependencies.AnyAsync(link => link.BlockedTaskId == taskId && link.Type == DependencyType.FinishToStart, cancellationToken))
            return false;

        await db.HoldDependenciesAsync(cancellationToken);
        return true;
    }
}
