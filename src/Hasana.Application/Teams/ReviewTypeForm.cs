using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Teams;

/// <summary>What a lead sets to add or change a Review type.</summary>
public sealed class ReviewTypeForm
{
    public long TeamId { get; set; }

    /// <summary>The type changed; null for a new one.</summary>
    public long? Id { get; set; }

    [DefinedValue(Refusal.UnknownReviewKind)]
    public ReviewKind Kind { get; set; }

    [NotBlank(Refusal.MissingReviewTypeName)]
    [MaxTextLength(Refusal.ReviewTypeNameTooLong, ReviewType.MAX_NAME_LENGTH)]
    public string Name { get; set; } = string.Empty;

    [MaxTextLength(Refusal.VerdictNameTooLong, VerdictNames.MAX_NAME_LENGTH)]
    public string ApproveName { get; set; } = string.Empty;

    [MaxTextLength(Refusal.VerdictNameTooLong, VerdictNames.MAX_NAME_LENGTH)]
    public string RequestChangesName { get; set; } = string.Empty;

    [MaxTextLength(Refusal.VerdictNameTooLong, VerdictNames.MAX_NAME_LENGTH)]
    public string RejectName { get; set; } = string.Empty;

    public bool IsRejectHidden { get; set; }

    /// <summary>The word of a Decision request type for "None of these, revise".</summary>
    [MaxTextLength(Refusal.VerdictNameTooLong, VerdictNames.MAX_NAME_LENGTH)]
    public string RevisionName { get; set; } = string.Empty;

    /// <summary>The word of a Decision request type for "Decline the proposal".</summary>
    [MaxTextLength(Refusal.VerdictNameTooLong, VerdictNames.MAX_NAME_LENGTH)]
    public string DeclineName { get; set; } = string.Empty;

    public bool IsDeclineHidden { get; set; }

    [DefinedValue(Refusal.UnknownReviewKind)]
    public DefaultReviewer DefaultReviewer { get; set; }

    [PositiveNumber(Refusal.InvalidReviewDueDays)]
    public int DueWorkingDays { get; set; } = ReviewDue.DEFAULT_WORKING_DAYS;

    [DefinedValue(Refusal.UnknownApprovalRule)]
    public ApprovalRule Rule { get; set; }

    [Chosen(Refusal.InvalidApprovalCount, When = nameof(IsCounted))]
    [PositiveNumber(Refusal.InvalidApprovalCount, When = nameof(IsCounted))]
    public int? ApprovalsAsked { get; set; }

    public bool IsRequired { get; set; }

    /// <summary>The deliverable kind a Work review type preselects, among those its team offers; null for none.</summary>
    public long? DeliverableKindId { get; set; }

    /// <summary>Whether the rule takes a number of Approves.</summary>
    public bool IsCounted => Kind == ReviewKind.WorkReview && Rule == ApprovalRule.AtLeast;
}
