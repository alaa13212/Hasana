using Hasana.Domain.Reviews;

namespace Hasana.Application.Teams;

/// <summary>A Review type as the Team policies panel shows it, with the team that owns it.</summary>
public sealed record ReviewTypeView(
    long Id,
    long TeamId,
    string TeamName,
    ReviewKind Kind,
    string Name,
    VerdictNames Verdicts,
    DefaultReviewer DefaultReviewer,
    int DueWorkingDays,
    ApprovalRule Rule,
    int? ApprovalsAsked,
    bool IsRequired,
    DecisionNames Outcomes,
    long? DeliverableKindId = null)
{
    /// <summary>The view of <paramref name="type" />, which needs its team loaded.</summary>
    public static ReviewTypeView From(ReviewType type) => new(type.Id, type.TeamId, type.Team.Name, type.Kind, type.Name, type.Verdicts, type.DefaultReviewer, type.DueWorkingDays,
        type.Rule, type.ApprovalsAsked, type.IsRequired, type.Outcomes, type.DeliverableKindId);
}
