using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>What "Request approval" asks, and changing the request later: the task, the reviewers and the approval rule.</summary>
public sealed class RequestApprovalForm
{
    public long TaskId { get; set; }

    [NotEmpty(Refusal.MissingReviewer)]
    public IReadOnlyList<long> ReviewerIds { get; set; } = [];

    [DefinedValue(Refusal.UnknownApprovalRule)]
    public ApprovalRule Rule { get; set; }

    /// <summary>The number of Approves needed under <see cref="ApprovalRule.AtLeast" />; ignored under the other rules.</summary>
    [Chosen(Refusal.InvalidApprovalCount, When = nameof(IsCounted))]
    [PositiveNumber(Refusal.InvalidApprovalCount, When = nameof(IsCounted))]
    public int? ApprovalsAsked { get; set; }

    /// <summary>Whether the rule takes a number of Approves.</summary>
    public bool IsCounted => Rule == ApprovalRule.AtLeast;
}
