using Hasana.Domain.Extensions;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Teams;

/// <summary>A Review type as one entry of the policy change list keeps it; <c>IsLeftToGitHub</c> says that it starts with a pull request.</summary>
public sealed record ReviewTypeRecord(
    string Name,
    ReviewKind Kind,
    VerdictNames Verdicts,
    DefaultReviewer DefaultReviewer,
    int DueWorkingDays,
    ApprovalRule Rule,
    int? ApprovalsAsked,
    bool IsRequired,
    DecisionNames Outcomes,
    bool IsLeftToGitHub = false)
{
    /// <summary>The record of <paramref name="type" />, which needs its deliverable kind loaded.</summary>
    public static ReviewTypeRecord From(ReviewType type) =>
        new(type.Name, type.Kind, type.Verdicts with { }, type.DefaultReviewer, type.DueWorkingDays, type.Rule, type.ApprovalsAsked, type.IsRequired, type.Outcomes with { },
            type.DeliverableKind is { IsMirrored: true });

    /// <summary>The record of the type <paramref name="view" /> shows, which preselects one of <paramref name="kinds" /> or none.</summary>
    public static ReviewTypeRecord From(ReviewTypeView view, IReadOnlyList<DeliverableKindView> kinds) =>
        new(view.Name, view.Kind, view.Verdicts, view.DefaultReviewer, view.DueWorkingDays, view.Rule, view.ApprovalsAsked, view.IsRequired, view.Outcomes,
            kinds.Any(kind => kind.Id == view.DeliverableKindId && kind.Carries.IsMirrored()));

    /// <summary>The record stored as <paramref name="values" />.</summary>
    public static ReviewTypeRecord From(IReadOnlyList<string> values) => new(
        values[0],
        Enum.Parse<ReviewKind>(values[1]),
        new VerdictNames { Approve = values[2], RequestChanges = values[3], Reject = values[4], IsRejectHidden = bool.Parse(values[5]) },
        Enum.Parse<DefaultReviewer>(values[6]),
        values[7].ParseInvariant<int>(),
        Enum.Parse<ApprovalRule>(values[8]),
        values[9].Length == 0 ? null : values[9].ParseInvariant<int>(),
        bool.Parse(values[10]),
        new DecisionNames { RevisionAsked = values[11], Declined = values[12], IsDeclineHidden = bool.Parse(values[13]) },
        values.Count > 14 && bool.Parse(values[14]));

    /// <summary>The values the change list stores, one string per part.</summary>
    public string[] ToValues() =>
    [
        Name, Kind.ToString(), Verdicts.Approve, Verdicts.RequestChanges, Verdicts.Reject, Verdicts.IsRejectHidden.ToString(), DefaultReviewer.ToString(),
        DueWorkingDays.ToInvariantString(), Rule.ToString(), ApprovalsAsked?.ToInvariantString() ?? string.Empty, IsRequired.ToString(),
        Outcomes.RevisionAsked, Outcomes.Declined, Outcomes.IsDeclineHidden.ToString(), IsLeftToGitHub.ToString(),
    ];
}
