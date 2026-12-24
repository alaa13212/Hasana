using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class TaskFollowing(HasanaDbContext db, IChangeActor actor) : ITaskFollowing
{
    public async Task FollowAsync(IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken)
    {
        long personId = actor.RequirePersonId();
        List<long> followedIds = await MineAmong(taskIds, personId).Select(follower => follower.TaskId).ToListAsync(cancellationToken);
        db.TaskFollowers.AddRange(taskIds.Except(followedIds).Select(taskId => new TaskFollower { TaskId = taskId, PersonId = personId }));
    }

    public async Task StopAsync(IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken) =>
        db.TaskFollowers.RemoveRange(await MineAmong(taskIds, actor.RequirePersonId()).ToListAsync(cancellationToken));

    private IQueryable<TaskFollower> MineAmong(IReadOnlyCollection<long> taskIds, long personId) =>
        db.TaskFollowers.Where(follower => follower.PersonId == personId && taskIds.Contains(follower.TaskId));
}
