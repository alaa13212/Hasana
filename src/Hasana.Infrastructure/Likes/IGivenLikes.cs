using Hasana.Application.Likes;

namespace Hasana.Infrastructure.Likes;

/// <summary>Reads Likes as the caller sees them, by the id of the thing liked, and passes them on.</summary>
internal interface IGivenLikes
{
    /// <summary>The Likes of each of <paramref name="taskIds" />, which the caller may read.</summary>
    Task<IReadOnlyDictionary<long, LikesView>> ReadOfTasksAsync(IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken);

    /// <summary>The Likes of each of <paramref name="commentIds" />, which the caller may read.</summary>
    Task<IReadOnlyDictionary<long, LikesView>> ReadOfCommentsAsync(IReadOnlyCollection<long> commentIds, CancellationToken cancellationToken);

    /// <summary>The Likes of the Status update with <paramref name="statusUpdateId" />, which the caller may read.</summary>
    Task<LikesView> ReadOfStatusUpdateAsync(long statusUpdateId, CancellationToken cancellationToken);

    /// <summary>The Likes of the goal's Status update with <paramref name="statusUpdateId" />, which the caller may read.</summary>
    Task<LikesView> ReadOfGoalStatusUpdateAsync(long statusUpdateId, CancellationToken cancellationToken);

    /// <summary>Adds the Likes of a duplicate to the task that stays, each person once, within the open change holding both; the duplicate keeps its own.</summary>
    Task MergeAsync(long duplicateId, long originalId, CancellationToken cancellationToken);
}
