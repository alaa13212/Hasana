using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Tasks;

/// <summary>An assignment of one task that its maker may still undo, with the state it replaced, what it added and the notices it still holds.</summary>
[Index(nameof(Token), IsUnique = true)]
[Index(nameof(TaskId))]
public sealed class AssignmentChange : ITaskScoped
{
    public long Id { get; set; }

    /// <summary>What the maker names the change by to undo it, shared with any Date change made in the same action.</summary>
    public Guid Token { get; set; }

    public long TaskId { get; set; }

    /// <summary>The id of the person who made the assignment.</summary>
    public long ActorId { get; set; }

    /// <summary>When the assignment can no longer be undone, and its held notices go out.</summary>
    public DateTimeOffset ExpiresAt { get; set; }

    public long? AssigneeIdBefore { get; set; }

    public long? AssigneeTeamIdBefore { get; set; }

    public long? SuggestedAssigneeIdBefore { get; set; }

    public DateTimeOffset? AssignedAtBefore { get; set; }

    public DateTimeOffset? IntakeEnteredAtBefore { get; set; }

    public DateTimeOffset? TriageTargetRemindedAtBefore { get; set; }

    public long? RequesterIdBefore { get; set; }

    public long? QuestionAskedByIdBefore { get; set; }

    public DateOnly? StartDateBefore { get; set; }

    public bool DidDropStartDate { get; set; }

    public long? AssigneeIdAfter { get; set; }

    public long? AssigneeTeamIdAfter { get; set; }

    public long? SuggestedAssigneeIdAfter { get; set; }

    public long? RequesterIdAfter { get; set; }

    public long? QuestionAskedByIdAfter { get; set; }

    public bool IsClosed { get; set; }

    public bool IsMilestone { get; set; }

    /// <summary>The ids of the followers the assignment added.</summary>
    public long[] AddedFollowerIds { get; set; } = [];

    /// <summary>The id of the hand-off row the assignment added; null when it added none.</summary>
    public long? AddedHandOffId { get; set; }

    /// <summary>The ids of the activity entries the assignment recorded.</summary>
    public long[] ActivityIds { get; set; } = [];

    /// <summary>The id of the person to tell of being assigned once the offer closes or expires; null for none.</summary>
    public long? HeldAssignedToPersonId { get; set; }

    /// <summary>The id of the team whose leads and Dispatchers to tell of landing in Intake once the offer closes or expires; null for none.</summary>
    public long? HeldLandedInTeamId { get; set; }

    /// <summary>Whether the assignment's notices wait until its maker has closed the offer to undo it.</summary>
    public bool IsNoticeHeld { get; set; }

    public TaskItem Task { get; set; } = null!;
}
