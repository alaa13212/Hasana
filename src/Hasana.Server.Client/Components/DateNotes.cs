using Hasana.Application.Tasks;

namespace Hasana.Server.Client.Components;

/// <summary>What a picker of a task's dates knows of the task: what it marks and says beside them, and whether a Start date waits for an assignee.</summary>
public sealed record DateNotes
{
    /// <summary>The Due date as saved, which says whether another one newly passes the Requested date; null for none.</summary>
    public DateOnly? DueDate { get; private init; }

    /// <summary>The Original due date where it differs from the Due date; null for none to mark.</summary>
    public DateOnly? OriginalDueDate { get; private init; }

    /// <summary>What a change of the dates reaches besides them.</summary>
    public TaskDateStakes Stakes { get; private init; }

    /// <summary>Whether the Due date is paused.</summary>
    public bool IsPaused { get; private init; }

    /// <summary>Whether the dates are those the task is accepted with, whose Requester is told only of another Due date than the Requested date.</summary>
    public bool IsAccepting { get; private init; }

    /// <summary>Whether the task has no assignee, without whom it is given no Start date with its first Due date.</summary>
    public bool IsUnassigned { get; private init; }

    /// <summary>Whether a Due date past the Requested date is news, which the leads of the team are told of.</summary>
    public bool ShouldTellLeads => Stakes.RequestedDate is { } requested && !(DueDate > requested);

    /// <summary>The notes for the reader with <paramref name="readerId" /> on the dates of the task a pane shows; null for a Milestone, whose date stands alone.</summary>
    public static DateNotes? From(TaskDetail task, long? readerId) => task.IsMilestone
        ? null
        : new DateNotes { DueDate = task.DueDate, OriginalDueDate = Moved(task.OriginalDueDate, task.DueDate), Stakes = TaskDateStakes.From(task, readerId), IsPaused = task.Pause is not null, IsUnassigned = task.Assignee is null };

    /// <summary>The notes for the reader with <paramref name="readerId" /> on the dates they accept the task a pane shows with; null for a Milestone, whose date stands alone.</summary>
    public static DateNotes? ForAccepting(TaskDetail task, long? readerId) => From(task, readerId) is { } notes ? notes with { IsAccepting = true } : null;

    /// <summary>The notes on the dates of the task a row shows, to which the reader has <paramref name="rights" />; null for a Milestone, whose date stands alone.</summary>
    public static DateNotes? From(TaskRow task, TaskRowRights? rights) => task.IsMilestone
        ? null
        : new DateNotes { DueDate = task.DueDate, OriginalDueDate = Moved(task.OriginalDueDate, task.DueDate), Stakes = rights?.Dates?.Stakes ?? default, IsPaused = task.IsPaused, IsUnassigned = task.Assignee is null };

    private static DateOnly? Moved(DateOnly? original, DateOnly? due) => original == due ? null : original;
}
