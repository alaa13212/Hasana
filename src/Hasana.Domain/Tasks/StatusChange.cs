using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Tasks;

/// <summary>A completing, reopening or declining of one task that its maker may still undo, with the state it replaced, what it closed and the notices it still holds.</summary>
[Index(nameof(Token), IsUnique = true)]
[Index(nameof(TaskId))]
public sealed class StatusChange : UndoableChangeBase
{
    public WorkStatus StatusBefore { get; set; }

    public WorkStatus StatusAfter { get; set; }

    public DateTimeOffset? ClosedAtBefore { get; set; }

    public DateTimeOffset? ClosedAtAfter { get; set; }

    /// <summary>Whether the change declined the task in triage.</summary>
    public bool IsDecline { get; set; }

    public long? QuestionAskedByIdBefore { get; set; }

    public DateTimeOffset? IntakeEnteredAtBefore { get; set; }

    public DateTimeOffset? IntakeEnteredAtAfter { get; set; }

    public DateTimeOffset? TriageTargetRemindedAtBefore { get; set; }

    public DateOnly? StartDateBefore { get; set; }

    public bool DidDropStartDate { get; set; }

    public DateOnly? MilestoneLateToldForBefore { get; set; }

    /// <summary>The task's assignee when the change was made.</summary>
    public long? AssigneeId { get; set; }

    /// <summary>The task's Assignee team when the change was made.</summary>
    public long? AssigneeTeamId { get; set; }

    public bool IsMilestone { get; set; }

    /// <summary>The ids of the Review rounds the change ended.</summary>
    public long[] EndedRoundIds { get; set; } = [];

    /// <summary>The ids of the Decision requests the change withdrew.</summary>
    public long[] WithdrawnRequestIds { get; set; } = [];

    /// <summary>The id of the Due date pause the change ended; null when it ended none.</summary>
    public long? EndedPauseId { get; set; }

    /// <summary>The places in Your move of the tasks waiting on the task that the change moved or marked.</summary>
    public List<MovedTaskPlace> MovedPlaces { get; set; } = [];

    /// <summary>The id of the Project activity entry recording a Milestone as reached; null for none.</summary>
    public long? MilestoneActivityId { get; set; }

    /// <summary>The ids of the tasks whose assignees to tell that a blocking task was completed.</summary>
    public long[] HeldReleasedTaskIds { get; set; } = [];

    /// <summary>The date of a reopened Milestone whose passing is to be told of; null for none.</summary>
    public DateOnly? HeldMilestoneLateFor { get; set; }

    /// <summary>Whether the change took the task out of an Intake or into one.</summary>
    public bool DidMoveIntake => IntakeEnteredAtBefore is not null || IntakeEnteredAtAfter is not null;

    /// <summary>The record of a change about to be made to <paramref name="task" />, holding how the task stands now.</summary>
    public static StatusChange Before(TaskItem task) => new()
    {
        TaskId = task.Id,
        StatusBefore = task.Status,
        ClosedAtBefore = task.ClosedAt,
        QuestionAskedByIdBefore = task.QuestionAskedById,
        IntakeEnteredAtBefore = task.IntakeEnteredAt,
        TriageTargetRemindedAtBefore = task.TriageTargetRemindedAt,
        StartDateBefore = task.StartDate,
        MilestoneLateToldForBefore = task.MilestoneLateToldFor,
        AssigneeId = task.AssigneeId,
        AssigneeTeamId = task.AssigneeTeamId,
        IsMilestone = task.IsMilestone,
    };

    /// <summary>Notes how the change left <paramref name="task" />.</summary>
    public void NoteAfter(TaskItem task)
    {
        StatusAfter = task.Status;
        ClosedAtAfter = task.ClosedAt;
        IntakeEnteredAtAfter = task.IntakeEnteredAt;
        DidDropStartDate = task.StartDate != StartDateBefore;
    }

    /// <summary>Whether <paramref name="task" /> is still open or closed as the change left it.</summary>
    public bool StandsOn(TaskItem task) => task.ClosedAt == ClosedAtAfter;

    /// <summary>Whether nothing on <paramref name="task" /> itself that undoing the change would put back has changed since.</summary>
    public bool IsUntouchedOn(TaskItem task) =>
        StandsOn(task)
        && task.Status == StatusAfter
        && task.IsMilestone == IsMilestone
        && task.QuestionAskedById is null
        && (!DidMoveIntake || task.AssigneeId == AssigneeId && task.AssigneeTeamId == AssigneeTeamId && task.IntakeEnteredAt == IntakeEnteredAtAfter)
        && !(DidDropStartDate && task.StartDate is not null);
}
