using Hasana.Application.Selections;
using Hasana.Application.Tasks;
using Hasana.Application.Workload;
using Hasana.Domain.Tasks;

namespace Hasana.Server.Client.Undo;

/// <summary>A change of a task, or of how the person arranged a page of their own, that the person just made and may still undo.</summary>
public sealed record UndoOffer
{
    /// <summary>The name of the task changed; null for a change of an arrangement.</summary>
    public string? TaskName { get; init; }

    /// <summary>What the change of an arrangement or of a Selection, or a merge, did, in words; null for another change of a task.</summary>
    public string? Words { get; init; }

    /// <summary>Puts back what the change of an arrangement took away, or undoes <see cref="UndoToken" /> on a list that shows it at once; null when the first took nothing, and for any other change of a task.</summary>
    public Func<Task>? PutBack { get; init; }

    /// <summary>The names of the person's own Rules that need fixing until the change is undone.</summary>
    public IReadOnlyList<string> RulesToFix { get; init; } = [];

    /// <summary>What undoes the change of a task; null when the message only lists kept dependents, and for a change of an arrangement.</summary>
    public Guid? UndoToken { get; init; }

    /// <summary>The Date change made, when the change moved dates or shifted dependents.</summary>
    public DateChangeResult? Dates { get; init; }

    /// <summary>Whether the change moved a Due date later, which a reason may explain.</summary>
    public bool IsReasonAsked { get; private init; }

    /// <summary>The assignment made, when the change assigned the task.</summary>
    public AssignmentChangeResult? Assignment { get; init; }

    /// <summary>The status given, when the change completed, reopened, declined or merged the task.</summary>
    public WorkStatus? Status { get; init; }

    /// <summary>Whether anything is offered to be undone.</summary>
    public bool CanUndo => UndoToken is not null || PutBack is not null;

    /// <summary>An offer for a change of how the person arranged their Home page or My Tasks, which <paramref name="putBack" /> undoes; null for one that changed nothing.</summary>
    public static UndoOffer OfArrangement(string words, Func<Task>? putBack) => new() { Words = words, PutBack = putBack };

    /// <summary>An offer for a Date change or dependency shift.</summary>
    public static UndoOffer OfDates(string taskName, DateChangeResult change) =>
        new() { TaskName = taskName, UndoToken = change.UndoToken, Dates = change, IsReasonAsked = change.IsPushedLater };

    /// <summary>An offer for the Date change of a Selection, which <paramref name="words" /> tell of.</summary>
    public static UndoOffer OfDates(string words, SelectionDatesResult change) => new()
    {
        Words = words,
        UndoToken = change.UndoToken,
        Dates = DateChangeResult.OfShifts(new DateShiftReadout(change.Shifted, change.Kept, change.UndoToken, change.UndoExpiresAt)),
        IsReasonAsked = change.IsDueDateLater,
    };

    /// <summary>An offer for an assignment and any Due date change it made.</summary>
    public static UndoOffer OfAssignment(string taskName, AssignmentChangeResult change) =>
        new() { TaskName = taskName, UndoToken = change.UndoToken, Assignment = change, Dates = change.Dates, IsReasonAsked = change.Dates?.IsPushedLater == true };

    /// <summary>An offer for completing, reopening, declining or merging a task.</summary>
    public static UndoOffer OfStatus(string taskName, StatusChangeResult change) =>
        new() { TaskName = taskName, UndoToken = change.UndoToken, Status = change.Status };

    /// <summary>An offer for a Workload move: dates, assignment, or both under one token.</summary>
    public static UndoOffer OfWorkloadMove(string taskName, WorkloadMoveResult move)
    {
        DateChangeResult? dates = move.Dates.UndoToken is not null || move.Dates.Shifted.Count + move.Dates.Kept.Count > 0 ? move.Dates : move.Assignment?.Dates;
        return new UndoOffer { TaskName = taskName, UndoToken = move.UndoToken, Dates = dates, Assignment = move.Assignment, IsReasonAsked = dates?.IsPushedLater == true };
    }
}
