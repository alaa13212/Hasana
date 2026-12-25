namespace Hasana.Infrastructure.Shifting;

/// <summary>Moves of different tasks' dates made as one action, under one ticket.</summary>
/// <param name="Moves">The moves.</param> <param name="Ticket">The ticket they can be undone under, and whether their notices wait; null for moves that offer no Undo and tell at once.</param>
internal sealed record DueDateMoveGroup(IReadOnlyList<DueDateMove> Moves, DateChangeTicket? Ticket)
{
    /// <summary>The tasks downstream of the tasks that the change already holds; null when it holds only the tasks.</summary>
    public HeldDownstream? Downstream { get; init; }

    /// <summary>The ids of other tasks of the action, which the shift leaves where they are.</summary>
    public IReadOnlySet<long> Fixed { get; init; } = new HashSet<long>();
}
