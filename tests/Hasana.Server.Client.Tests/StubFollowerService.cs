using Hasana.Application.Tasks;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IFollowerService" /> that records the follows and unfollows.</summary>
internal sealed class StubFollowerService : IFollowerService
{
    public List<long> Follows { get; } = new();

    public List<long> Unfollows { get; } = new();

    public Task FollowTaskAsync(long taskId, CancellationToken cancellationToken)
    {
        Follows.Add(taskId);
        return Task.CompletedTask;
    }

    public Task UnfollowTaskAsync(long taskId, CancellationToken cancellationToken)
    {
        Unfollows.Add(taskId);
        return Task.CompletedTask;
    }
}
