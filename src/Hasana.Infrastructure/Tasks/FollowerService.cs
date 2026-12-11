using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class FollowerService(HasanaDbContext db, ITaskAccess tasks, ICurrentSession session) : IFollowerService
{
    public async Task FollowTaskAsync(long taskId, CancellationToken cancellationToken)
    {
        TaskItem task = await tasks.RequireReadAsync(taskId, cancellationToken);
        long personId = session.RequirePersonId();
        if (await db.TaskFollowers.AnyAsync(follower => follower.TaskId == task.Id && follower.PersonId == personId, cancellationToken))
            return;

        db.TaskFollowers.Add(new TaskFollower { TaskId = task.Id, PersonId = personId });
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task UnfollowTaskAsync(long taskId, CancellationToken cancellationToken)
    {
        TaskItem task = await tasks.RequireReadAsync(taskId, cancellationToken);
        long personId = session.RequirePersonId();
        TaskFollower? following = await db.TaskFollowers.SingleOrDefaultAsync(follower => follower.TaskId == task.Id && follower.PersonId == personId, cancellationToken);
        if (following is null)
            return;

        db.TaskFollowers.Remove(following);
        await db.SaveChangesAsync(cancellationToken);
    }
}
