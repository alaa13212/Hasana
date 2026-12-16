using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>What is asked of one deliverable: its name, whether it is optional, its reviewers and its approval rule.</summary>
public sealed class DeliverableForm
{
    /// <summary>The id of the deliverable changed; null for a new one.</summary>
    public long? Id { get; set; }

    /// <summary>The Review type the request is asked with; null for none.</summary>
    public long? TypeId { get; set; }

    /// <summary>Needed only when the review has several deliverables asked without a Review type; a typed one takes its type's name.</summary>
    [MaxTextLength(Refusal.DeliverableNameTooLong, Deliverable.MAX_NAME_LENGTH)]
    public string Name { get; set; } = string.Empty;

    public bool IsOptional { get; set; }

    /// <summary>The people named; those a project rule requires are added to them unless the deliverable is optional.</summary>
    [NotEmpty(Refusal.MissingReviewer, When = nameof(HasNoTeam))]
    public IReadOnlyList<long> ReviewerIds { get; set; } = [];

    /// <summary>The team asked to route this deliverable to a teammate; null when naming people directly.</summary>
    public long? TeamId { get; set; }

    [DefinedValue(Refusal.UnknownApprovalRule)]
    public ApprovalRule Rule { get; set; }

    /// <summary>The number of Approves needed under <see cref="ApprovalRule.AtLeast" />; ignored under the other rules.</summary>
    [Chosen(Refusal.InvalidApprovalCount, When = nameof(IsCounted))]
    [PositiveNumber(Refusal.InvalidApprovalCount, When = nameof(IsCounted))]
    public int? ApprovalsAsked { get; set; }

    /// <summary>The Review due date; null keeps the one it has, or gives a new deliverable the default.</summary>
    public DateOnly? DueDate { get; set; }

    /// <summary>Whether the rule takes a number of Approves.</summary>
    public bool IsCounted => Rule == ApprovalRule.AtLeast;

    /// <summary>Whether no team is named to route the deliverable.</summary>
    public bool HasNoTeam => TeamId is null;
}
