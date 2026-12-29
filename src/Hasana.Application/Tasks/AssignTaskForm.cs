namespace Hasana.Application.Tasks;

/// <summary>What assigning a task asks: the task, and the person to assign, the team to assign, or both to name a person of one of their teams.</summary>
public sealed class AssignTaskForm
{
    public long TaskId { get; set; }

    /// <summary>The id of the person; null to assign a team alone.</summary>
    public long? PersonId { get; set; }

    /// <summary>The id of the team; null to leave it to the person's memberships.</summary>
    public long? TeamId { get; set; }

    /// <summary>The Due date to set when accepting a task; null defaults to the Requested date when accepting from Intake, and keeps the Due date of a Repeat copy or of a task with no Requested date. Giving a person a task out of an Intake is refused without it when the task has neither date, and always for an agent.</summary>
    public DateOnly? DueDate { get; set; }

    /// <summary>The Start date to set beside the Due date when accepting a task; null for none, or to leave the one it has.</summary>
    public DateOnly? StartDate { get; set; }

    /// <summary>Whether the assignment's notices wait until the person closes the offer to undo it.</summary>
    public bool IsNoticeHeld { get; set; }
}
