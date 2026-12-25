using Hasana.Application.Visibility;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class TaskFollowing(HasanaDbContext db, IVisibility visibility, IChangeActor actor) : ITaskFollowing
{
    public async Task<IReadOnlySet<long>> FindNotAllowedAsync(IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        return (await db.Tasks.Where(scope.TasksOnlyFromBelow).Where(task => taskIds.Contains(task.Id)).Select(task => task.Id).ToListAsync(cancellationToken)).ToHashSet();
    }

    public async Task FollowAsync(IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken)
    {
        long personId = actor.RequirePersonId();
        List<long> followedIds = await MineAmong(taskIds, personId).Select(follower => follower.TaskId).ToListAsync(cancellationToken);
        db.TaskFollowers.AddRange(taskIds.Except(followedIds).Select(taskId => new TaskFollower { TaskId = taskId, PersonId = personId }));
        db.StoppedFollowers.RemoveRange(await StoppedAmong(taskIds, [personId]).ToListAsync(cancellationToken));
    }

    public async Task<bool> AddAsync(IReadOnlyCollection<long> taskIds, IReadOnlyCollection<long> personIds, CancellationToken cancellationToken)
    {
        var following = await db.TaskFollowers.Where(follower => taskIds.Contains(follower.TaskId) && personIds.Contains(follower.PersonId))
            .Select(follower => new { follower.TaskId, follower.PersonId }).ToListAsync(cancellationToken);
        var stopped = await StoppedAmong(taskIds, personIds).Select(entry => new { entry.TaskId, entry.PersonId }).ToListAsync(cancellationToken);
        long[] activeIds = await db.People.Where(person => personIds.Contains(person.Id) && person.DeactivatedAt == null).Select(person => person.Id).ToArrayAsync(cancellationToken);
        List<TaskFollower> added = taskIds.SelectMany(taskId => activeIds, (taskId, personId) => new { TaskId = taskId, PersonId = personId }).Except(following).Except(stopped)
            .Select(pair => new TaskFollower { TaskId = pair.TaskId, PersonId = pair.PersonId }).ToList();
        db.TaskFollowers.AddRange(added);
        return added.Count + following.Count > 0;
    }

    public async Task StopAsync(IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken)
    {
        long personId = actor.RequirePersonId();
        List<TaskFollower> followed = await MineAmong(taskIds, personId).ToListAsync(cancellationToken);
        long[] stoppedIds = await StoppedAmong(taskIds, [personId]).Select(stopped => stopped.TaskId).ToArrayAsync(cancellationToken);
        db.TaskFollowers.RemoveRange(followed);
        db.StoppedFollowers.AddRange(followed.Select(follower => follower.TaskId).Except(stoppedIds).Select(taskId => new StoppedFollower { TaskId = taskId, PersonId = personId }));
    }

    private IQueryable<StoppedFollower> StoppedAmong(IReadOnlyCollection<long> taskIds, IReadOnlyCollection<long> personIds) =>
        db.StoppedFollowers.Where(stopped => taskIds.Contains(stopped.TaskId) && personIds.Contains(stopped.PersonId));

    private IQueryable<TaskFollower> MineAmong(IReadOnlyCollection<long> taskIds, long personId) =>
        db.TaskFollowers.Where(follower => follower.PersonId == personId && taskIds.Contains(follower.TaskId));
}
