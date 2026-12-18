using Hasana.Domain.Comments;

namespace Hasana.Infrastructure.Tasks;

/// <summary>Makes the people a save newly mentions followers of the task.</summary>
internal interface IMentionFollowing
{
    /// <summary>Makes each active person among <paramref name="mentions" /> a follower of the task with <paramref name="taskId" />, unless they follow it already.</summary>
    Task FollowMentionedPeopleAsync(long taskId, IReadOnlyList<MentionLink> mentions, CancellationToken cancellationToken);
}
