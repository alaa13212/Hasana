using Hasana.Domain.Comments;

namespace Hasana.Infrastructure.Tasks;

/// <summary>Makes the people a save newly mentions followers of the task.</summary>
internal interface IMentionFollowing
{
    /// <summary>
    ///     Makes each active person among <paramref name="mentions" /> a follower of the task with <paramref name="taskId" /> in the open
    ///     change, unless they follow it already; teams, other kinds and deactivated people make nobody follow.
    /// </summary>
    Task FollowAsync(long taskId, IReadOnlyList<MentionLink> mentions, CancellationToken cancellationToken);
}
