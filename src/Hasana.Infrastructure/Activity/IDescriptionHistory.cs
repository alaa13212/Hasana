using Hasana.Domain.Activity;

namespace Hasana.Infrastructure.Activity;

/// <summary>Writes the history of a task's description.</summary>
internal interface IDescriptionHistory
{
    /// <summary>
    ///     Adds the change to the task's activity history, saved with the next save: folded into the person's latest entry when they made it
    ///     in the same mode within five minutes of that entry's first save, which an edit back to the entry's start removes. Answers
    ///     what the entry keeps; null for one removed.
    /// </summary>
    Task<DescriptionRevision?> RecordAsync(DescriptionEdit edit, CancellationToken cancellationToken);
}
