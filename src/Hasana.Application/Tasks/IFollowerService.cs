using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Tasks;

[RemoteService]
public interface IFollowerService
{
    /// <summary>
    ///     Makes the caller a follower of a task they may read; following twice changes nothing. Refuses with <see cref="Refusal.UnknownTask" />, or with
    ///     <see cref="Refusal.FollowingNotAllowed" /> when they read it only by following a task below it.
    /// </summary>
    Task FollowTaskAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>Stops the caller following a task they may read, refusing with <see cref="Refusal.UnknownTask" /> otherwise; not following changes nothing.</summary>
    Task UnfollowTaskAsync(long taskId, CancellationToken cancellationToken);
}
