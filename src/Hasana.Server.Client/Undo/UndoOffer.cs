using Hasana.Application.Tasks;
using Hasana.Application.Workload;
using Hasana.Domain.Tasks;

namespace Hasana.Server.Client.Undo;

/// <summary>A task change the person just made and may still undo.</summary>
public sealed record UndoOffer
{
    /// <summary>The name of the task changed.</summary>
    public required string TaskName { get; init; }

    /// <summary>What undoes the change; null when the message only lists kept dependents.</summary>
    public Guid? UndoToken { get; init; }

    /// <summary>The Date change made, when the change moved dates or shifted dependents.</summary>
    public DateChangeResult? Dates { get; init; }

    /// <summary>The assignment made, when the change assigned the task.</summary>
    public AssignmentChangeResult? Assignment { get; init; }

    /// <summary>The status given, when the change completed, reopened or declined the task.</summary>
    public WorkStatus? Status { get; init; }

    /// <summary>An offer for a Date change or dependency shift.</summary>
    public static UndoOffer OfDates(string taskName, DateChangeResult change) =>
        new() { TaskName = taskName, UndoToken = change.UndoToken, Dates = change };

    /// <summary>An offer for an assignment and any Due date change it made.</summary>
    public static UndoOffer OfAssignment(string taskName, AssignmentChangeResult change) =>
        new() { TaskName = taskName, UndoToken = change.UndoToken, Assignment = change, Dates = change.Dates };

    /// <summary>An offer for completing, reopening or declining a task.</summary>
    public static UndoOffer OfStatus(string taskName, StatusChangeResult change) =>
        new() { TaskName = taskName, UndoToken = change.UndoToken, Status = change.Status };

    /// <summary>An offer for a Workload move: dates, assignment, or both under one token.</summary>
    public static UndoOffer OfWorkloadMove(string taskName, WorkloadMoveResult move) =>
        new()
        {
            TaskName = taskName,
            UndoToken = move.UndoToken,
            Dates = move.Dates.UndoToken is not null || move.Dates.Shifted.Count + move.Dates.Kept.Count > 0 ? move.Dates : move.Assignment?.Dates,
            Assignment = move.Assignment,
        };
}
