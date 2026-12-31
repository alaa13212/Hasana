using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>What the asking side of a task sets to add or change an Expected deliverable.</summary>
public sealed class ExpectedDeliverableForm
{
    public long TaskId { get; set; }

    /// <summary>The id of the Expected deliverable changed; null for a new one.</summary>
    public long? Id { get; set; }

    /// <summary>The kind expected, among those a review request offers on the task or the one it has; null for none.</summary>
    public long? KindId { get; set; }

    /// <summary>Its name; empty only with a kind, whose name it then goes by.</summary>
    [NotBlank(Refusal.MissingExpectedDeliverableName, When = nameof(HasNoKind))]
    [MaxTextLength(Refusal.DeliverableNameTooLong, ExpectedDeliverable.MAX_NAME_LENGTH)]
    public string Name { get; set; } = string.Empty;

    [MaxTextLength(Refusal.ExpectedDeliverableNoteTooLong, ExpectedDeliverable.MAX_NOTE_LENGTH)]
    public string Note { get; set; } = string.Empty;

    /// <summary>The id of the person who is to approve it; null for nobody or a team.</summary>
    public long? ApproverId { get; set; }

    /// <summary>The id of the team that is to approve it; null for nobody or a person.</summary>
    [LeftOut(Refusal.ReviewReviewerNotAllowed, When = nameof(HasApprover))]
    public long? ApproverTeamId { get; set; }

    /// <summary>Whether no kind is picked.</summary>
    public bool HasNoKind => KindId is null;

    /// <summary>Whether a person is to approve it.</summary>
    public bool HasApprover => ApproverId is not null;

    /// <summary>The form that changes <paramref name="expected" /> of the task with <paramref name="taskId" />.</summary>
    public static ExpectedDeliverableForm From(ExpectedDeliverableView expected, long taskId) => new()
    {
        TaskId = taskId,
        Id = expected.Id,
        KindId = expected.Kind?.Id,
        Name = expected.Name,
        Note = expected.Note,
        ApproverId = expected.Approver?.Id,
        ApproverTeamId = expected.ApproverTeam?.Id,
    };
}
