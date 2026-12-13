using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class FollowerService(HasanaDbContext db, IWorkChanges changes, ICurrentSession session) : IFollowerService
{
    public async Task FollowTaskAsync(long taskId, CancellationToken cancellationToken) =>
        await changes.ChangeTaskAsReaderAsync(taskId, async task =>
        {
            long personId = session.RequirePersonId();
            if (!await db.TaskFollowers.AnyAsync(follower => follower.TaskId == task.Id && follower.PersonId == personId, cancellationToken))
                db.TaskFollowers.Add(new TaskFollower { TaskId = task.Id, PersonId = personId });
        }, cancellationToken);

    public async Task UnfollowTaskAsync(long taskId, CancellationToken cancellationToken) =>
        await changes.ChangeTaskAsReaderAsync(taskId, async task =>
        {
            long personId = session.RequirePersonId();
            TaskFollower? following = await db.TaskFollowers.SingleOrDefaultAsync(follower => follower.TaskId == task.Id && follower.PersonId == personId, cancellationToken);
            if (following is not null)
                db.TaskFollowers.Remove(following);
        }, cancellationToken);
}
