using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.MyWork;

internal sealed class MyTaskPlaces(HasanaDbContext db, TimeProvider clock) : IMyTaskPlaces
{
    public async Task<MovedTaskPlace?> BringBackAsync(TaskItem task, CancellationToken cancellationToken)
    {
        if (task.AssigneeId is not { } personId)
            return null;

        if (await HoldIfDependentAsync(task.Id, cancellationToken)
            && await db.Tasks.Where(TaskWaits.IS_BLOCKED).AnyAsync(blocked => blocked.Id == task.Id, cancellationToken))
            return null;

        (MyTaskPlace place, MovedTaskPlace moved) = await PutOnTopAsync(personId, task.Id, cancellationToken);
        place.IsBack = true;
        return moved;
    }

    public async Task<MovedTaskPlace?> ReopenAsync(TaskItem task, DateTimeOffset closedAt, CancellationToken cancellationToken)
    {
        if (task.AssigneeId is not { } personId)
            return null;

        (MyTaskPlace place, MovedTaskPlace moved) = await PutOnTopAsync(personId, task.Id, cancellationToken);
        if (closedAt < clock.GetUtcNow() - MyTaskPlace.COMPLETED_SPAN)
            place.PutIn(null);

        return moved;
    }

    public async Task GiveSectionsBackAsync(UndoableChangeBase undone, CancellationToken cancellationToken)
    {
        foreach (MyTaskPlace place in await db.MyTaskPlaces.Where(place => place.TaskId == undone.TaskId && place.LeftByToken == undone.Token).ToListAsync(cancellationToken))
            place.PutIn(place.SectionId);
    }

    public async Task PutAskedOnTopAsync(long personId, IReadOnlyList<long> taskIds, CancellationToken cancellationToken)
    {
        Dictionary<long, MyTaskPlace> places = await db.MyTaskPlaces.Where(place => place.PersonId == personId && taskIds.Contains(place.TaskId))
            .ToDictionaryAsync(place => place.TaskId, cancellationToken);
        Rank(new Arrangement(personId, taskIds, new HashSet<long>()), places);
    }

    public async Task ArrangeAsync(Arrangement arrangement, CancellationToken cancellationToken)
    {
        Dictionary<long, MyTaskPlace> places = await db.MyTaskPlaces.Where(place => place.PersonId == arrangement.PersonId && place.Task.ClosedAt == null)
            .ToDictionaryAsync(place => place.TaskId, cancellationToken);
        Rank(arrangement, places);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task PutInAsync(MyTaskPlace wanted, CancellationToken cancellationToken)
    {
        if (await db.MyTaskPlaces.FindAsync([wanted.PersonId, wanted.TaskId], cancellationToken) is { } place)
        {
            place.PutIn(wanted.SectionId);
            return;
        }

        wanted.Rank = MyTaskPlace.RankOf(clock.GetUtcNow());
        db.MyTaskPlaces.Add(wanted);
    }

    public async Task<MovedTaskPlace?> ForgetBackAsync(TaskItem task, CancellationToken cancellationToken)
    {
        if (task.AssigneeId is not { } personId)
            return null;

        await HoldIfDependentAsync(task.Id, cancellationToken);
        await db.HoldPersonSharedAsync(personId, cancellationToken);
        if (await db.MyTaskPlaces.FindAsync([personId, task.Id], cancellationToken) is not { IsBack: true } place)
            return null;

        place.IsBack = false;
        return new MovedTaskPlace { PersonId = personId, TaskId = task.Id, RankBefore = place.Rank, IsBackBefore = true, RankAfter = place.Rank };
    }

    public async Task PutBackAsync(IReadOnlyList<MovedTaskPlace> moved, CancellationToken cancellationToken)
    {
        if (moved.Count == 0)
            return;

        await db.HoldDependenciesAsync(cancellationToken);
        foreach (MovedTaskPlace before in moved)
        {
            await db.HoldPersonSharedAsync(before.PersonId, cancellationToken);
            if (await db.MyTaskPlaces.FindAsync([before.PersonId, before.TaskId], cancellationToken) is { } place && before.PutBack(place))
                db.MyTaskPlaces.Remove(place);
        }
    }

    /// <summary>Ranks the tasks of <paramref name="arrangement" /> above everything on the person's My Tasks, giving those not in <paramref name="places" /> a place.</summary>
    private void Rank(Arrangement arrangement, Dictionary<long, MyTaskPlace> places)
    {
        long top = MyTaskPlace.RankOf(clock.GetUtcNow());
        foreach ((int index, long taskId) in arrangement.TaskIds.Index())
        {
            if (!places.TryGetValue(taskId, out MyTaskPlace? place))
                db.MyTaskPlaces.Add(place = new MyTaskPlace { PersonId = arrangement.PersonId, TaskId = taskId });

            place.Rank = top + index;
            place.IsBack = arrangement.Back.Contains(taskId);
        }
    }

    /// <summary>Puts the task with <paramref name="taskId" /> above everything on the person's My Tasks, in the group it is in.</summary>
    private async Task<(MyTaskPlace Place, MovedTaskPlace Moved)> PutOnTopAsync(long personId, long taskId, CancellationToken cancellationToken)
    {
        await db.HoldPersonSharedAsync(personId, cancellationToken);
        MyTaskPlace? place = await db.MyTaskPlaces.FindAsync([personId, taskId], cancellationToken);
        MovedTaskPlace moved = new() { PersonId = personId, TaskId = taskId, RankBefore = place?.Rank, IsBackBefore = place?.IsBack ?? false };
        if (place is null)
            db.MyTaskPlaces.Add(place = new MyTaskPlace { PersonId = personId, TaskId = taskId });

        place.Rank = MyTaskPlace.RankOf(clock.GetUtcNow());
        moved.RankAfter = place.Rank;
        return (place, moved);
    }

    /// <summary>Holds a task that has a finish to start blocking task, and answers whether it has one.</summary>
    private async Task<bool> HoldIfDependentAsync(long taskId, CancellationToken cancellationToken)
    {
        if (!await db.Dependencies.Where(Dependency.IS_FINISH_TO_START).AnyAsync(link => link.BlockedTaskId == taskId, cancellationToken))
            return false;

        await db.HoldDependenciesAsync(cancellationToken);
        return true;
    }
}
