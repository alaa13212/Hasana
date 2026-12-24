using Hasana.Application.Tasks;
using Hasana.Infrastructure.Changes;

namespace Hasana.Infrastructure.Tasks;

internal sealed class FollowerService(IWorkChanges changes, ITaskFollowing following) : IFollowerService
{
    public async Task FollowTaskAsync(long taskId, CancellationToken cancellationToken) =>
        await changes.ChangeTaskAsReaderAsync(taskId, task => following.FollowAsync([task.Id], cancellationToken), cancellationToken);

    public async Task UnfollowTaskAsync(long taskId, CancellationToken cancellationToken) =>
        await changes.ChangeTaskAsReaderAsync(taskId, task => following.StopAsync([task.Id], cancellationToken), cancellationToken);
}
