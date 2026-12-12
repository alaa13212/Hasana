using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Tasks;

/// <summary>Where whoever enters a task's Request chain or becomes its assignee starts to follow it.</summary>
internal interface IAutomaticFollowing
{
    /// <summary>Makes the person with <paramref name="personId" /> a Follower of <paramref name="task" />, saved with the next save, unless they are one.</summary>
    Task FollowAsync(TaskItem task, long personId, CancellationToken cancellationToken);
}
