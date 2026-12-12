using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;

namespace Hasana.Infrastructure.Tasks;

internal sealed class AutomaticFollowing(HasanaDbContext db) : IAutomaticFollowing
{
    public async Task FollowAsync(TaskItem task, long personId, CancellationToken cancellationToken)
    {
        if (await db.TaskFollowers.FindAsync([task.Id, personId], cancellationToken) is null)
            db.TaskFollowers.Add(new TaskFollower { TaskId = task.Id, PersonId = personId });
    }
}
