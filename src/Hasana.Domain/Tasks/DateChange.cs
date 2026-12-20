using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Tasks;

/// <summary>
///     A move of one task's dates that its maker may still undo, with what it moved and the notices it still holds: the move by hand, or a shift it made,
///     each under the same token.
/// </summary>
[Index(nameof(Token), nameof(TaskId), IsUnique = true)]
[Index(nameof(TaskId))]
public sealed class DateChange : ITaskScoped, IDueDateConcern
{
    public long Id { get; set; }

    /// <summary>What the maker names the change by to undo it, shared by the move and the shifts it made.</summary>
    public Guid Token { get; set; }

    public long TaskId { get; set; }

    /// <summary>The id of the person who made the change.</summary>
    public long ActorId { get; set; }

    /// <summary>When the change can no longer be undone, and its held notices go out.</summary>
    public DateTimeOffset ExpiresAt { get; set; }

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

    /// <summary>The ids of the activity entries the change recorded.</summary>
    public long[] ActivityIds { get; set; } = [];

    /// <summary>The ids of the tasks the change left in conflict whose assignees it still has to tell; set on one change of its token while its notices are held.</summary>
    public long[] ConflictTaskIds { get; set; } = [];

    public bool ShouldTellRequester { get; set; }

    public bool DidPassRequested { get; set; }

    /// <summary>Whether the change's notices wait until its maker has closed the offer to undo it.</summary>
    public bool IsNoticeHeld { get; set; }

    public TaskItem Task { get; set; } = null!;
}
