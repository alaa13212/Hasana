using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Tasks;

/// <summary>
///     A move of one task's dates that its maker may still undo, with what it moved and the notices it still holds: the move by hand, or a shift it made,
///     each under the same token.
/// </summary>
[Index(nameof(Token), nameof(TaskId), IsUnique = true)]
[Index(nameof(TaskId))]
public sealed class DateChange : LateNewsChangeBase, IDueDateConcern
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

    /// <summary>The id of the blocking task whose new dependency shifted the task, of which the assignee is still to be told; null for none.</summary>
    public long? HeldBlockingTaskId { get; set; }

    /// <summary>Ends the offer to undo the change at <paramref name="now" />, leaving it only the notice of its new dependency.</summary>
    public void EndOffer(DateTimeOffset now)
    {
        ExpiresAt = now;
        IsNoticeHeld = false;
    }
}
