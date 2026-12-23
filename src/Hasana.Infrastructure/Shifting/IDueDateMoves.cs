using Hasana.Application.Tasks;

namespace Hasana.Infrastructure.Shifting;

/// <summary>Moves a task's dates and does all that follows from it.</summary>
internal interface IDueDateMoves
{
    /// <summary>
    ///     Makes <paramref name="move" />: changes the task, writes its activity and, for a Milestone, the project's, notes the move on an open Due date pause,
    ///     keeps the Date change for Undo or tells those concerned at once, and shifts the dependents. Answers what moved, with the token that undoes it when
    ///     the move has a ticket and moved a date. Refuses a Start date the task cannot hold. Rights are the caller's to check.
    /// </summary>
    Task<DateChangeResult> MoveAsync(DueDateMove move, CancellationToken cancellationToken);
}
