using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Tasks;

[RemoteService]
public interface IFollowerService
{
    /// <summary>Makes the caller a follower of a task they may read, refusing with <see cref="Refusal.UnknownTask" /> otherwise; following twice changes nothing.</summary>
    Task FollowTaskAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>Stops the caller following a task they may read, under the same rule as <see cref="FollowTaskAsync" />; not following changes nothing.</summary>
    Task UnfollowTaskAsync(long taskId, CancellationToken cancellationToken);
}
