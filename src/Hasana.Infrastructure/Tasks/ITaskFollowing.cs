namespace Hasana.Infrastructure.Tasks;

/// <summary>Makes the caller a follower of tasks they may read, or stops it, or makes others follow, within the open change and in the same queries however many tasks there are.</summary>
internal interface ITaskFollowing
{
    /// <summary>Those of the tasks the caller reads only by following a task below them, which they may not make themselves a follower of.</summary>
    Task<IReadOnlySet<long>> FindNotAllowedAsync(IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken);

    /// <summary>Follows those of the tasks the caller does not follow yet; the caller asks <see cref="FindNotAllowedAsync" /> first.</summary>
    Task FollowAsync(IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken);

    /// <summary>
    ///     Makes those with <paramref name="personIds" /> who are active followers of each of the tasks they never stopped following; answers whether any of them follows any of
    ///     the tasks now.
    /// </summary>
    Task<bool> AddAsync(IReadOnlyCollection<long> taskIds, IReadOnlyCollection<long> personIds, CancellationToken cancellationToken);

    /// <summary>Stops following those of the tasks the caller follows.</summary>
    Task StopAsync(IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken);
}
