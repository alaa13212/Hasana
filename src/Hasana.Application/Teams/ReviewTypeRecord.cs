using Hasana.Domain.Extensions;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Teams;

/// <summary>A Review type as one entry of the policy change list keeps it.</summary>
public sealed record ReviewTypeRecord(
    string Name,
    ReviewKind Kind,
    string Approve,
    string RequestChanges,
    string Reject,
    bool IsRejectHidden,
    DefaultReviewer DefaultReviewer,
    int DueWorkingDays,
    ApprovalRule Rule,
    int? ApprovalsAsked,
    bool IsRequired,
    string Revision = "",
    string Decline = "",
    bool IsDeclineHidden = false)
{
    /// <summary>The record of <paramref name="type" />.</summary>
    public static ReviewTypeRecord From(ReviewType type) =>
        new ReviewTypeRecord(type.Name, type.Kind, string.Empty, string.Empty, string.Empty, false, type.DefaultReviewer, type.DueWorkingDays, type.Rule, type.ApprovalsAsked, type.IsRequired)
            .With(type.Verdicts, type.Outcomes);

    /// <summary>The record of the type <paramref name="view" /> shows.</summary>
    public static ReviewTypeRecord From(ReviewTypeView view) =>
        new ReviewTypeRecord(view.Name, view.Kind, string.Empty, string.Empty, string.Empty, false, view.DefaultReviewer, view.DueWorkingDays, view.Rule, view.ApprovalsAsked, view.IsRequired)
            .With(view.Verdicts, view.Outcomes);

    /// <summary>The record stored as <paramref name="values" />.</summary>
    public static ReviewTypeRecord From(IReadOnlyList<string> values) => new(
        values[0],
        Enum.Parse<ReviewKind>(values[1]),
        values[2],
        values[3],
        values[4],
        bool.Parse(values[5]),
        Enum.Parse<DefaultReviewer>(values[6]),
        values[7].ParseInvariant<int>(),
        Enum.Parse<ApprovalRule>(values[8]),
        values[9].Length == 0 ? null : values[9].ParseInvariant<int>(),
        bool.Parse(values[10]),
        values[11],
        values[12],
        bool.Parse(values[13]));

    /// <summary>The values the change list stores, one string per part.</summary>
    public string[] ToValues() =>
    [
        Name, Kind.ToString(), Approve, RequestChanges, Reject, IsRejectHidden.ToString(), DefaultReviewer.ToString(), DueWorkingDays.ToInvariantString(),
        Rule.ToString(), ApprovalsAsked?.ToInvariantString() ?? string.Empty, IsRequired.ToString(), Revision, Decline, IsDeclineHidden.ToString(),
    ];

    private ReviewTypeRecord With(VerdictNames verdicts, DecisionNames outcomes) => this with
    {
        Approve = verdicts.Approve,
        RequestChanges = verdicts.RequestChanges,
        Reject = verdicts.Reject,
        IsRejectHidden = verdicts.IsRejectHidden,
        Revision = outcomes.RevisionAsked,
        Decline = outcomes.Declined,
        IsDeclineHidden = outcomes.IsDeclineHidden,
    };
}
