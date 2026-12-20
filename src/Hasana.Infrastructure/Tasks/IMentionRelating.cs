using Hasana.Domain.Comments;

namespace Hasana.Infrastructure.Tasks;

/// <summary>Relates a task to the tasks a save newly mentions on it.</summary>
internal interface IMentionRelating
{
    /// <summary>
    ///     Relates the task with <paramref name="taskId" /> to each task among <paramref name="mentions" /> the caller may read and link to it, leaving out those that may not be related,
    ///     within an open change holding the tasks.
    /// </summary>
    Task RelateMentionedTasksAsync(long taskId, IReadOnlyList<MentionLink> mentions, CancellationToken cancellationToken);
}
