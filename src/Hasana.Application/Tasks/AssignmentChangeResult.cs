using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>What assigning or forwarding a task changed, with the token that undoes it and any Due date change it made.</summary>
public sealed record AssignmentChangeResult
{
    /// <summary>The result of an assignment that changed nothing.</summary>
    public static readonly AssignmentChangeResult NONE = new();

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

    /// <summary>What assigning a task to the person named <paramref name="name" /> is expected to give, before the server says what undoes it.</summary>
    public static AssignmentChangeResult Expected(string name) => new() { AssigneeName = name };

    /// <summary>The result of an assignment that offers no Undo, with the Due date change it made, null for none.</summary>
    public static AssignmentChangeResult WithoutUndo(DateChangeResult? dates) => new() { Dates = dates };

    /// <summary>What assigning <paramref name="task" /> changed, as it stands after.</summary>
    public static AssignmentChangeResult From(TaskItem task, AssignmentChangeReadout readout) => new()
    {
        UndoToken = readout.UndoToken,
        UndoExpiresAt = readout.UndoExpiresAt,
        AssigneeName = readout.AssigneeName,
        TeamName = readout.TeamName,
        SuggestedAssigneeName = readout.SuggestedAssigneeName,
        IsInIntake = task.IsInIntake,
        Dates = readout.Dates,
    };
}

/// <summary>What undoes an assignment and until when, the names of whom the task is with after it, null for none, and the Due date change it made.</summary>
public readonly record struct AssignmentChangeReadout(
    Guid UndoToken,
    DateTimeOffset UndoExpiresAt,
    string? AssigneeName,
    string? TeamName,
    string? SuggestedAssigneeName,
    DateChangeResult? Dates);
