using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>A task's dates before and after a Date change, and the token that undoes it.</summary>
public sealed record DateChangeResult
{
    /// <summary>What undoes the change until <see cref="UndoExpiresAt" />; null when nothing changed.</summary>
    public Guid? UndoToken { get; init; }

    /// <summary>When <see cref="UndoToken" /> stops working; null when nothing changed.</summary>
    public DateTimeOffset? UndoExpiresAt { get; init; }

    public DateMove Due { get; init; }

    public DateMove Start { get; init; }

    /// <summary>Whether clearing the Due date stopped the task's Repeat.</summary>
    public bool DidStopRepeat { get; init; }
}
