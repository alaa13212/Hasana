using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Teams;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Reviews;

/// <summary>A team's named preset of a Work review or Decision request, offered by the team and the teams below it.</summary>
[Index(nameof(TeamId))]
public sealed class ReviewType : ITeamPolicyRow
{
    public const int MAX_NAME_LENGTH = Deliverable.MAX_NAME_LENGTH;

    public long Id { get; set; }

    public long TeamId { get; set; }

    public ReviewKind Kind { get; set; }

    [StringLength(MAX_NAME_LENGTH)] public string Name { get; set; } = string.Empty;

    /// <summary>The words for the verdicts of a Work review type.</summary>
    public VerdictNames Verdicts { get; set; } = VerdictNames.Standard;

    /// <summary>The words for the decisions of a Decision request type.</summary>
    public DecisionNames Outcomes { get; set; } = DecisionNames.Standard;

    public DefaultReviewer DefaultReviewer { get; set; }

    /// <summary>How many working days ahead the Review due date or answer-by date is.</summary>
    public int DueWorkingDays { get; set; } = ReviewDue.DEFAULT_WORKING_DAYS;

    /// <summary>The approval rule of a Work review type.</summary>
    public ApprovalRule Rule { get; set; }

    public int? ApprovalsAsked { get; set; }

    /// <summary>Whether a Decision request type asks Required requests.</summary>
    public bool IsRequired { get; set; }

    /// <summary>The id of the deliverable kind a Work review type preselects; null for none.</summary>
    public long? DeliverableKindId { get; set; }

    public Team Team { get; set; } = null!;

    public DeliverableKind? DeliverableKind { get; set; }
}
