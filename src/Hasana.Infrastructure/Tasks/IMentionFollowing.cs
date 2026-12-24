namespace Hasana.Infrastructure.Tasks;

/// <summary>Makes the people a save newly mentions followers of its task.</summary>
internal interface IMentionFollowing
{
    /// <summary>Makes each active person that one of <paramref name="mentioning" /> mentions a follower of it, in the same queries however many tasks there are, unless they follow it already or are the caller, who reads it only by following a task below it.</summary>
    Task FollowMentionedPeopleAsync(IReadOnlyCollection<MentioningTask> mentioning, CancellationToken cancellationToken);
}
