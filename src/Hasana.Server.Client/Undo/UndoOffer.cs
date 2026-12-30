using Hasana.Application.Selections;
using Hasana.Application.Tasks;
using Hasana.Application.Workload;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Undo;

/// <summary>A change of a task, of a project's dates or of how a page is arranged, that the person just made and may still undo.</summary>
public sealed record UndoOffer
{
    /// <summary>The name of the task changed; null for any other change.</summary>
    public string? TaskName { get; init; }

    /// <summary>What the change of an arrangement or of a Selection, or a merge, did, or what a message of words alone says; null for another change of a task and for a change of a project's dates.</summary>
    public string? Words { get; init; }

    /// <summary>Puts back what the change of an arrangement took away, or a project's earlier dates; null when it took nothing, and for a change of a task.</summary>
    public Func<Task>? PutBack { get; init; }

    /// <summary>The names of the person's own Rules that need fixing until the change is undone.</summary>
    public IReadOnlyList<string> RulesToFix { get; init; } = [];

    /// <summary>What undoes the change of a task; null when the message only lists kept dependents, and for a change of an arrangement or of a project's dates.</summary>
    public Guid? UndoToken { get; init; }

    /// <summary>What undoes the change of each task of a Selection whose status changed; empty for any other change.</summary>
    public IReadOnlyList<Guid> UndoTokens { get; init; } = [];

    /// <summary>How many tasks of a Selection whose status changed keep it when the others are undone.</summary>
    public int KeptCount { get; private init; }

    /// <summary>How many subtasks the completed tasks left open.</summary>
    public int OpenSubtaskCount { get; private init; }

    /// <summary>The next copy that completing the task made; null for none.</summary>
    public NextCopy? NextCopy { get; private init; }

    /// <summary>The Date change made, when the change moved dates or shifted dependents.</summary>
    public DateChangeResult? Dates { get; init; }

    /// <summary>The change of a project's dates; null for any other change.</summary>
    public ProjectDatesChange? ProjectDates { get; private init; }

    /// <summary>Whether the change moved a Due date later, which a reason may explain.</summary>
    public bool IsReasonAsked { get; private init; }

    /// <summary>The assignment made, when the change assigned the task.</summary>
    public AssignmentChangeResult? Assignment { get; init; }

    /// <summary>The status given, when the change started, stopped, completed, reopened, declined or merged the task or did so to a Selection.</summary>
    public WorkStatus? Status { get; init; }

    /// <summary>The status the task had before it was given <see cref="Status" />; null when that is not known.</summary>
    public WorkStatus? StatusBefore { get; init; }

    /// <summary>The change as the screens show it, which shows as undone at once; null for one that shows as undone once it is read again.</summary>
    public SentChange? Change { get; init; }

    /// <summary>The offer as the server answers the change, null for none; null when it did already.</summary>
    public Task<UndoOffer?>? Answer { get; init; }

    /// <summary>Whether undoing leaves the change and only takes back the shifts it made, as of a dependency.</summary>
    public bool IsOfShiftsAlone { get; init; }

    /// <summary>Runs with the undoing as it begins, which fails when it is refused; null for nothing.</summary>
    public Func<Task, Task>? OnUndo { get; init; }

    /// <summary>Whether anything is offered to be undone.</summary>
    public bool CanUndo => UndoToken is not null || UndoTokens.Count > 0 || PutBack is not null || Answer is not null;

    /// <summary>An offer for a change of how the Home page, My Tasks or a project is arranged, which <paramref name="putBack" /> undoes; null for one that changed nothing.</summary>
    public static UndoOffer OfArrangement(string words, Func<Task>? putBack) => new() { Words = words, PutBack = putBack };

    /// <summary>A message that says <paramref name="words" /> and offers nothing to undo.</summary>
    public static UndoOffer OfWords(string words) => new() { Words = words };

    /// <summary>What undoes the change on the server, once that answered it; null for an offer of nothing to undo.</summary>
    public async Task<Guid?> ReadTokenAsync() => UndoToken ?? (Answer is null ? null : (await Answer)?.UndoToken);

    /// <summary>An offer for a Date change or dependency shift.</summary>
    public static UndoOffer OfDates(string taskName, DateChangeResult change) =>
        new() { TaskName = taskName, UndoToken = change.UndoToken, Dates = change, IsReasonAsked = change.IsPushedLater };

    /// <summary>An offer for a change of a project's dates, which <paramref name="putBack" /> undoes.</summary>
    public static UndoOffer OfDates(ProjectDatesChange change, Func<Task> putBack) => new() { ProjectDates = change, PutBack = putBack };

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

    /// <summary>An offer for starting, stopping, completing, reopening, declining or merging a task.</summary>
    public static UndoOffer OfStatus(string taskName, StatusChangeResult change) =>
        new() { TaskName = taskName, UndoToken = change.UndoToken, Status = change.Status, StatusBefore = change.StatusBefore, NextCopy = change.NextCopy, OpenSubtaskCount = change.OpenSubtaskCount };

    /// <summary>An offer for giving the tasks of a Selection a status, which <paramref name="words" /> tell of.</summary>
    public static UndoOffer OfStatus(string words, SelectionStatusResult change) =>
        new() { Words = words, UndoTokens = change.UndoTokens, KeptCount = change.KeptCount, OpenSubtaskCount = change.OpenSubtaskCount };

    /// <summary>An offer for a Workload move: dates, assignment, or both under one token.</summary>
    public static UndoOffer OfWorkloadMove(string taskName, WorkloadMoveResult move)
    {
        DateChangeResult? dates = move.Dates.UndoToken is not null || move.Dates.Shifted.Count + move.Dates.Kept.Count > 0 ? move.Dates : move.Assignment?.Dates;
        return new UndoOffer { TaskName = taskName, UndoToken = move.UndoToken, Dates = dates, Assignment = move.Assignment, IsReasonAsked = dates?.IsPushedLater == true };
    }
}
