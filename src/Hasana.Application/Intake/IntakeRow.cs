using Hasana.Application.People;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Intake;

/// <summary>A task waiting in an Intake, with who asked for it, who they hoped would do it, when they need it, and whether it is past the triage target, and since when it has waited there.</summary>
public sealed record IntakeRow(long Id, string Name, WorkStatus Status, PersonSummary? Requester, PersonSummary? SuggestedAssignee, DateOnly? RequestedDate = null, bool IsPastTriageTarget = false, string? StatusName = null, DateTimeOffset? EnteredAt = null)
{
    /// <summary>Whether it is an Outside request.</summary>
    public bool IsOutside { get; init; }

    /// <summary>The row of <paramref name="task" />, which needs its requester and suggested assignee loaded.</summary>
    public static IntakeRow From(TaskItem task, bool isPastTriageTarget) =>
        new(task.Id, task.Name, task.Status,
            task.Requester is null ? null : PersonSummary.From(task.Requester),
            task.SuggestedAssignee is null ? null : PersonSummary.From(task.SuggestedAssignee),
            task.RequestedDate,
            isPastTriageTarget, task.PendingTypeName, task.IntakeEnteredAt)
        {
            IsOutside = task.IsOutside,
        };
}
