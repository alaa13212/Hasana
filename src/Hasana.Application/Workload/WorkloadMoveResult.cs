using Hasana.Application.Tasks;

namespace Hasana.Application.Workload;

/// <summary>What a Workload move changed: its Date change and assignment, sharing one token that undoes both, and whether the member became the Suggested assignee in their team's Intake.</summary>
public sealed record WorkloadMoveResult(DateChangeResult Dates, bool IsSuggested, AssignmentChangeResult? Assignment = null)
{
    /// <summary>What undoes the whole move, dates and assignment together; null when nothing changed.</summary>
    public Guid? UndoToken => Dates.UndoToken ?? Assignment?.UndoToken;

    /// <summary>When <see cref="UndoToken" /> stops working; null when nothing changed.</summary>
    public DateTimeOffset? UndoExpiresAt => Dates.UndoExpiresAt ?? Assignment?.UndoExpiresAt;
}
