namespace Hasana.Application.Tasks;

/// <summary>What assigning a task changed, with the token that undoes it and any Due date change it made.</summary>
public sealed record AssignmentChangeResult
{
    /// <summary>What undoes the assignment and any dates it moved until <see cref="UndoExpiresAt" />; null when nothing changed.</summary>
    public Guid? UndoToken { get; init; }

    /// <summary>When <see cref="UndoToken" /> stops working; null when nothing changed.</summary>
    public DateTimeOffset? UndoExpiresAt { get; init; }

    /// <summary>The name of the person the task was assigned to directly; null when it went to a team or Intake.</summary>
    public string? AssigneeName { get; init; }

    /// <summary>The name of the team the task was assigned to.</summary>
    public string? TeamName { get; init; }

    /// <summary>The name of the Suggested assignee when the task went to a team's Intake with one; null otherwise.</summary>
    public string? SuggestedAssigneeName { get; init; }

    /// <summary>Whether the task waits in <see cref="TeamName" />'s Intake after the assignment.</summary>
    public bool IsInIntake { get; init; }

    /// <summary>The Due date change and dependent shifts the assignment made, if any.</summary>
    public DateChangeResult? Dates { get; init; }
}
