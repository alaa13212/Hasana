namespace Hasana.Infrastructure.Tasks;

/// <summary>Makes the caller a follower of tasks they may read, or stops it, within the open change and in the same queries however many tasks there are.</summary>
internal interface ITaskFollowing
{
    /// <summary>Follows those of the tasks the caller does not follow yet.</summary>
    Task FollowAsync(IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken);

    /// <summary>Stops following those of the tasks the caller follows.</summary>
    Task StopAsync(IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken);
}
