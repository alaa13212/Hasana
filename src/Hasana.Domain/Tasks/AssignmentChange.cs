using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Tasks;

/// <summary>An assignment of one task that its maker may still undo, with the state it replaced, what it added and the notices it still holds.</summary>
[Index(nameof(Token), IsUnique = true)]
[Index(nameof(TaskId))]
public sealed class AssignmentChange : UndoableChangeBase
{
    public long? AssigneeIdBefore { get; set; }

    public long? AssigneeTeamIdBefore { get; set; }

    public long? SuggestedAssigneeIdBefore { get; set; }

    public long? LastAssignedByIdBefore { get; set; }

    public DateTimeOffset? AssignedAtBefore { get; set; }

    public DateTimeOffset? IntakeEnteredAtBefore { get; set; }

    public DateTimeOffset? TriageTargetRemindedAtBefore { get; set; }

    public long? RequesterIdBefore { get; set; }

    /// <summary>Whose question to the Requester was unanswered before the change.</summary>
    public QuestionAsker QuestionAskerBefore { get; set; }

    public DateOnly? StartDateBefore { get; set; }

    public bool DidDropStartDate { get; set; }

    public long? AssigneeIdAfter { get; set; }

    public long? AssigneeTeamIdAfter { get; set; }

    public long? SuggestedAssigneeIdAfter { get; set; }

    public long? RequesterIdAfter { get; set; }

    /// <summary>Whose question to the Requester was unanswered after the change.</summary>
    public QuestionAsker QuestionAskerAfter { get; set; }

    public bool IsClosed { get; set; }

    public bool IsMilestone { get; set; }

    /// <summary>The ids of the followers the assignment added.</summary>
    public long[] AddedFollowerIds { get; set; } = [];

    /// <summary>The id of the hand-off row the assignment added; null when it added none.</summary>
    public long? AddedHandOffId { get; set; }

    /// <summary>The id of the person to tell of being assigned once the offer closes or expires; null for none.</summary>
    public long? HeldAssignedToPersonId { get; set; }

    /// <summary>The id of the team whose Intake the task landed in, to be told of once the offer closes or expires; null for none.</summary>
    public long? HeldLandedInTeamId { get; set; }
}
