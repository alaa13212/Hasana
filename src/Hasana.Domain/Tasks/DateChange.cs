using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Tasks;

/// <summary>A move of a task's dates that its maker may still undo, with what it moved and the notices it still holds.</summary>
[Index(nameof(Token), IsUnique = true)]
[Index(nameof(TaskId))]
public sealed class DateChange : ITaskScoped
{
    public long Id { get; set; }

    /// <summary>What the maker names the move by to undo it.</summary>
    public Guid Token { get; set; }

    public long TaskId { get; set; }

    /// <summary>The id of the person who moved the dates.</summary>
    public long ActorId { get; set; }

    /// <summary>When the move can no longer be undone, and its held notices go out.</summary>
    public DateTimeOffset ExpiresAt { get; set; }

    public bool IsDueDateMoved { get; set; }

    public DateOnly? DueDateBefore { get; set; }

    public DateOnly? DueDateAfter { get; set; }

    public bool IsStartDateMoved { get; set; }

    public DateOnly? StartDateBefore { get; set; }

    public DateOnly? StartDateAfter { get; set; }

    public DateOnly? OriginalDueDateBefore { get; set; }

    /// <summary>Whether the move counted as a manual push.</summary>
    public bool DidCountPush { get; set; }

    /// <summary>The Repeat the move stopped by clearing the Due date; null when it stopped none.</summary>
    public Repeat? StoppedRepeat { get; set; }

    /// <summary>The id of the Due date pause the move was made during; null when there was none.</summary>
    public long? PauseId { get; set; }

    public DateTimeOffset? PauseDueDateChangedAtBefore { get; set; }

    /// <summary>The ids of the activity entries the move recorded.</summary>
    public long[] ActivityIds { get; set; } = [];

    public bool ShouldTellRequester { get; set; }

    public bool DidPassRequested { get; set; }

    /// <summary>Whether the move's notices wait until its maker has closed the offer to undo it.</summary>
    public bool IsNoticeHeld { get; set; }

    public TaskItem Task { get; set; } = null!;
}
