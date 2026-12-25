using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Infrastructure.Changes;

namespace Hasana.Infrastructure.Tasks;

internal sealed class FollowerService(IWorkChanges changes, ITaskFollowing following) : IFollowerService
{
    public async Task FollowTaskAsync(long taskId, CancellationToken cancellationToken) =>
        await changes.ChangeTaskAsReaderAsync(taskId, async task =>
        {
            if ((await following.FindNotAllowedAsync([task.Id], cancellationToken)).Count > 0)
                throw new RefusedException(Refusal.FollowingNotAllowed);

            await following.FollowAsync([task.Id], cancellationToken);
        }, cancellationToken);

    public async Task UnfollowTaskAsync(long taskId, CancellationToken cancellationToken) =>
        await changes.ChangeTaskAsReaderAsync(taskId, task => following.StopAsync([task.Id], cancellationToken), cancellationToken);
}
