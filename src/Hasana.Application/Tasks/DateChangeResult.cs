namespace Hasana.Application.Tasks;

/// <summary>A task's dates after a move, what they were before, and the token that undoes it.</summary>
public sealed record DateChangeResult
{
    /// <summary>What undoes the move, for five minutes; null when nothing moved.</summary>
    public Guid? UndoToken { get; init; }

    /// <summary>When <see cref="UndoToken" /> stops working; null when nothing moved.</summary>
    public DateTimeOffset? UndoExpiresAt { get; init; }

    public DateOnly? PreviousDueDate { get; init; }

    public DateOnly? DueDate { get; init; }

    public DateOnly? PreviousStartDate { get; init; }

    public DateOnly? StartDate { get; init; }

    /// <summary>Whether clearing the Due date stopped the task's Repeat.</summary>
    public bool DidStopRepeat { get; init; }
}
