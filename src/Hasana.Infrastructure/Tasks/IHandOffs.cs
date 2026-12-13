using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Tasks;

/// <summary>Where an assignee who passes their task to another team joins its Request chain.</summary>
internal interface IHandOffs
{
    /// <summary>
    ///     When the caller moving <paramref name="task" />, not yet moved, to <paramref name="placement" /> hands it off, adds them
    ///     to its Request chain, makes them a Follower and records it in the history, all saved with the next save; answers whether it was a hand-off.
    /// </summary>
    Task<bool> RecordAsync(TaskItem task, AssignmentPlacement placement, CancellationToken cancellationToken);
}
