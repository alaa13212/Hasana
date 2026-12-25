using Hasana.Application.Tasks;

namespace Hasana.Application.Workload;

/// <summary>What a Workload move changed: its Date change and assignment, sharing one token that undoes both, and whether the member became the Suggested assignee in their team's Intake.</summary>
public sealed record WorkloadMoveResult(DateChangeResult Dates, bool IsSuggested, AssignmentChangeResult? Assignment = null)
{
    /// <summary>The result of a move that changed nothing.</summary>
    public static readonly WorkloadMoveResult NONE = new(DateChangeResult.NONE, false);

    /// <summary>What undoes the whole move, dates and assignment together; null when nothing changed.</summary>
    public Guid? UndoToken => Dates.UndoToken ?? Assignment?.UndoToken;

    /// <summary>When <see cref="UndoToken" /> stops working; null when nothing changed.</summary>
    public DateTimeOffset? UndoExpiresAt => Dates.UndoExpiresAt ?? Assignment?.UndoExpiresAt;

    /// <summary>The result of a move that changed <paramref name="dates" /> and made <paramref name="assignment" />, null for none.</summary>
    public static WorkloadMoveResult From(DateChangeResult dates, AssignmentChangeResult? assignment) => new(dates, assignment is { IsInIntake: true }, assignment);
}
