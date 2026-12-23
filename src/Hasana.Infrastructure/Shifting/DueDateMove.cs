using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Shifting;

/// <summary>A move of a task's dates to make within the open change: which task, to what and how.</summary>
internal sealed record DueDateMove(TaskItem Task, DueDateMoveKind Kind)
{
    /// <summary>The new Due date; null leaves it.</summary>
    public DateUpdate? Due { get; init; }

    /// <summary>The new Start date; null leaves it, unless the Due date takes it along.</summary>
    public DateUpdate? Start { get; init; }

    /// <summary>The reason given for the new Due date, which a Milestone's date drops; null when none was given.</summary>
    public string? Reason { get; init; }

    /// <summary>The ticket the move can be undone under, and whether its notices wait; null for a move that offers no Undo and tells at once.</summary>
    public DateChangeTicket? Ticket { get; init; }

    /// <summary>The tasks downstream of the task that the change already holds; null when it holds only the task.</summary>
    public HeldDownstream? Downstream { get; init; }
}
