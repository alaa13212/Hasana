using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Tasks;

/// <summary>
///     A move of one task's dates that its maker may still undo, with what it moved and the notices it still holds: the move by hand, or a shift it made,
///     each under the same token.
/// </summary>
[Index(nameof(Token), nameof(TaskId), IsUnique = true)]
[Index(nameof(TaskId))]
public sealed class DateChange : UndoableChangeBase, IDueDateConcern
{
    public DateMove Due { get; set; }

    public DateMove Start { get; set; }

    public DateOnly? OriginalDueDateBefore { get; set; }

    /// <summary>Whether the change moved the task's dates as a shift, for a move of another task.</summary>
    public bool IsShift { get; set; }

    /// <summary>Whether the change counted as a push.</summary>
    public bool DidCountPush { get; set; }

    /// <summary>The Repeat the change stopped by clearing the Due date; null when it stopped none.</summary>
    public Repeat? StoppedRepeat { get; set; }

    /// <summary>The id of the Due date pause the change was made during; null when there was none.</summary>
    public long? PauseId { get; set; }

    public DateTimeOffset? PauseDueDateChangedAtBefore { get; set; }

    /// <summary>The id of the Project activity entry recording a Milestone's date moving; null for any other task.</summary>
    public long? MilestoneActivityId { get; set; }

    public bool ShouldTellRequester { get; set; }

    public bool DidPassRequested { get; set; }

    /// <summary>The id of the blocking task whose new dependency shifted the task, of which the assignee is told once the offer closes, ends or is taken; null for none.</summary>
    public long? HeldBlockingTaskId { get; set; }

    /// <summary>The date of the Milestone, already passed, of which people are told once the offer closes or ends; null for none.</summary>
    public DateOnly? HeldMilestoneLateFor { get; set; }

    public DateOnly? MilestoneLateToldForBefore { get; set; }

    /// <summary>Holds the news that the date <paramref name="task" />, a Milestone, moved to has passed.</summary>
    public void HoldMilestoneLate(TaskItem task)
    {
        HeldMilestoneLateFor = task.DueDate;
        MilestoneLateToldForBefore = task.MilestoneLateToldFor;
        task.MilestoneLateToldFor = task.DueDate;
    }
}
