using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>A task's dates before and after a Date change, the dependents it shifted and kept, and the token that undoes it all.</summary>
public sealed record DateChangeResult
{
    /// <summary>What undoes the change until <see cref="UndoExpiresAt" />; null when nothing changed or the change offers no Undo.</summary>
    public Guid? UndoToken { get; init; }

    /// <summary>When <see cref="UndoToken" /> stops working; null when nothing changed or the change offers no Undo.</summary>
    public DateTimeOffset? UndoExpiresAt { get; init; }

    public DateMove Due { get; init; }

    public DateMove Start { get; init; }

    /// <summary>Whether the task is a Milestone, whose plain date asks no reason.</summary>
    public bool IsMilestone { get; init; }

    /// <summary>Whether the Due date moved later on a task that is no Milestone, which a reason may explain.</summary>
    public bool IsPushedLater => !IsMilestone && Due.To > Due.From;

    /// <summary>Whether clearing the Due date stopped the task's Repeat.</summary>
    public bool DidStopRepeat { get; init; }

    /// <summary>The dependent tasks the change shifted, in the order they moved.</summary>
    public IReadOnlyList<ShiftedTask> Shifted { get; init; } = [];

    /// <summary>The dependent tasks left in conflict, with why.</summary>
    public IReadOnlyList<KeptTask> Kept { get; init; } = [];
}
