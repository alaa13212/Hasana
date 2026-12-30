using Hasana.Domain.Goals;

namespace Hasana.Infrastructure.Goals;

/// <summary>Writes a goal's activity.</summary>
internal interface IGoalActivityLog
{
    /// <summary>Adds <paramref name="entry" /> as a change the caller makes now, saved with the next save.</summary>
    void Record(GoalActivity entry);

    /// <summary>As <see cref="Record" />, for a change Hasana makes.</summary>
    void RecordByHasana(GoalActivity entry);

    /// <summary>
    ///     Adds <paramref name="edit" />, saved with the next save: folded
    ///     into the caller's latest entry when they made it within five minutes of that entry's first save, which an edit back to the entry's start removes.
    ///     Answers what the entry keeps; null for one removed.
    /// </summary>
    Task<GoalDescriptionRevision?> RecordDescriptionAsync(GoalDescriptionEdit edit, CancellationToken cancellationToken);
}
