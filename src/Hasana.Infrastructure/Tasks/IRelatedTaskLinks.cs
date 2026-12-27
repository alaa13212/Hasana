using Hasana.Application.Refusals;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Tasks;

/// <summary>Adds and takes away the links of Related tasks, recording each in the activity of both tasks, within an open change holding the tasks.</summary>
internal interface IRelatedTaskLinks
{
    /// <summary>The refusal that stops relating the two tasks: <see cref="Refusal.RelatedToOwnSubtask" /> or <see cref="Refusal.RelatedLimitReached" />; null when they may be related, or already are.</summary>
    Task<Refusal?> CheckAsync(long taskId, long otherId, CancellationToken cancellationToken);

    /// <summary>Relates the two tasks, which changes nothing when they are related already.</summary>
    Task RelateAsync(long taskId, long otherId, CancellationToken cancellationToken);

    /// <summary>Takes the relation of the two tasks away, which changes nothing when they are not related.</summary>
    Task UnrelateAsync(long taskId, long otherId, CancellationToken cancellationToken);

    /// <summary>Relates the tasks the duplicate of <paramref name="merge" /> is related to to the original instead, leaving out those that may not be related to it, in a few queries however many there are, and notes both in it.</summary>
    Task MergeAsync(MergeChange merge, CancellationToken cancellationToken);

    /// <summary>Relates the duplicate of <paramref name="merge" /> again to what the merge took it from, and the original no longer; refuses with <see cref="Refusal.UndoChangedSince" /> when a relation may not be made any more.</summary>
    Task UndoMergeAsync(MergeChange merge, CancellationToken cancellationToken);

    /// <summary>
    ///     Relates each of <paramref name="pairs" /> that may be related and is not yet, in a few queries however many there are, leaving out a task and itself, a task and its own
    ///     subtasks at any depth, and a pair that would take either task past <see cref="Hasana.Domain.Tasks.RelatedTask.MAX_PER_TASK" />; the activity of both tasks tells of it only when <paramref name="isRecorded" />.
    /// </summary>
    Task RelateAllAsync(IReadOnlyCollection<TaskPair> pairs, bool isRecorded, CancellationToken cancellationToken);

    /// <summary>Removes the links of every one of <paramref name="taskIds" /> for good, telling the tasks that lose one; nothing is recorded in any activity.</summary>
    Task RemoveAllAsync(long[] taskIds, CancellationToken cancellationToken);
}
