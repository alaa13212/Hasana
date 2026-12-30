using Hasana.Application.People;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Intake;

/// <summary>A task waiting in an Intake, with who asked for it, who they hoped would do it, when they need it, and whether it is past the triage target, and since when it has waited there.</summary>
public sealed record IntakeRow(long Id, string Name, WorkStatus Status, PersonSummary? Requester, PersonSummary? SuggestedAssignee, DateOnly? RequestedDate = null, bool IsPastTriageTarget = false, string? StatusName = null, DateTimeOffset? EnteredAt = null)
{
    /// <summary>Whether it is an Outside request.</summary>
    public bool IsOutside { get; init; }

    /// <summary>Whether it waits for its Requester to answer a question.</summary>
    public bool IsWaitingOnRequester { get; init; }

    /// <summary>Whether assigning it must name a Due date, since it has neither that nor a Requested date.</summary>
    public bool IsDueDateNeeded { get; init; }

    /// <summary>The note its assignee returned it with; null when nobody returned it since it was last assigned.</summary>
    public string? ReturnNote { get; init; }

    /// <summary>The row of <paramref name="task" />, which needs its requester and suggested assignee loaded, with what <paramref name="readout" /> read beside it.</summary>
    public static IntakeRow From(TaskItem task, IntakeRowReadout readout) =>
        new(task.Id, task.Name, task.Status,
            task.Requester is null ? null : PersonSummary.From(task.Requester),
            task.SuggestedAssignee is null ? null : PersonSummary.From(task.SuggestedAssignee),
            task.RequestedDate,
            readout.IsPastTriageTarget, task.PendingTypeName, task.IntakeEnteredAt)
        {
            IsOutside = task.IsOutside,
            IsWaitingOnRequester = task.IsWaitingOnRequester,
            IsDueDateNeeded = new AcceptDates(task.RequestedDate, task.DueDate, IsRepeatCopy: false).IsDueDateNeeded,
            ReturnNote = readout.ReturnNote,
        };

    /// <summary>The row with what differs between <paramref name="before" /> and <paramref name="after" />, its task as its pane showed it.</summary>
    public IntakeRow Following(TaskDetail before, TaskDetail after) => this with
    {
        Name = before.Name == after.Name ? Name : after.Name,
        Status = before.Status == after.Status ? Status : after.Status,
        RequestedDate = before.RequestedDate == after.RequestedDate ? RequestedDate : after.RequestedDate,
        IsWaitingOnRequester = before.IsWaitingOnRequester == after.IsWaitingOnRequester ? IsWaitingOnRequester : after.IsWaitingOnRequester,
        IsDueDateNeeded = new AcceptDates(after.RequestedDate, after.DueDate, after.IsRepeatCopyInIntake).IsDueDateNeeded,
        ReturnNote = before.ReturnNote == after.ReturnNote ? ReturnNote : after.ReturnNote,
    };

    /// <summary>The row with the name and status of <paramref name="row" />, the same task as another list shows it.</summary>
    public IntakeRow With(TaskRow row) => this with { Name = row.Name, Status = row.Status, StatusName = row.StatusName };
}
