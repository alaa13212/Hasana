using Hasana.Application.Tasks;

namespace Hasana.Application.Selections;

/// <summary>What changing the dates of a Selection moved, with the token that undoes it all.</summary>
/// <param name="MovedCount">How many of the tasks had another date before.</param>
public sealed record SelectionDatesResult(int MovedCount)
{
    /// <summary>The result of a change that moved nothing.</summary>
    public static readonly SelectionDatesResult NONE = new(0);

    /// <summary>What undoes every date moved, shifts included, until <see cref="UndoExpiresAt" />; null when nothing moved.</summary>
    public Guid? UndoToken { get; init; }

    /// <summary>When <see cref="UndoToken" /> stops working; null when nothing moved.</summary>
    public DateTimeOffset? UndoExpiresAt { get; init; }

    /// <summary>Whether a Due date moved later on a task that is no Milestone, which a reason may explain.</summary>
    public bool IsDueDateLater { get; init; }

    /// <summary>The dependents outside the Selection that shifted, in the order they moved.</summary>
    public IReadOnlyList<ShiftedTask> Shifted { get; init; } = [];

    /// <summary>The dependents outside the Selection left in conflict, with why.</summary>
    public IReadOnlyList<KeptTask> Kept { get; init; } = [];

    /// <summary>What <paramref name="changes" />, one for each task of the Selection, moved together, with the dependents they shifted and kept.</summary>
    public static SelectionDatesResult From(IReadOnlyList<DateChangeResult> changes, DateShiftReadout shifts)
    {
        int count = changes.Count(change => change.Due.IsMoved || change.Start.IsMoved);
        return count == 0
            ? NONE
            : new SelectionDatesResult(count)
            {
                UndoToken = shifts.UndoToken,
                UndoExpiresAt = shifts.UndoExpiresAt,
                IsDueDateLater = changes.Any(change => change.IsPushedLater),
                Shifted = shifts.Shifted,
                Kept = shifts.Kept,
            };
    }
}
