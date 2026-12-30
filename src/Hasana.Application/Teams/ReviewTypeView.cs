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
    /// <summary>The view of <paramref name="type" />, which needs its team loaded, preselecting the kind with <paramref name="deliverableKindId" />.</summary>
    public static ReviewTypeView From(ReviewType type, long? deliverableKindId) => new(type.Id, type.TeamId, type.Team.Name, type.Kind, type.Name, type.Verdicts, type.DefaultReviewer, type.DueWorkingDays,
        type.Rule, type.ApprovalsAsked, type.IsRequired, type.Outcomes, deliverableKindId);

    /// <summary>The type <paramref name="form" /> adds to its own team, under <paramref name="id" /> until the server gives it one.</summary>
    public static ReviewTypeView From(ReviewTypeForm form, long id) =>
        new ReviewTypeView(id, form.TeamId, string.Empty, form.Kind, string.Empty, VerdictNames.Standard, form.DefaultReviewer, form.DueWorkingDays, form.Rule, null, form.IsRequired, DecisionNames.Standard).With(form);

    /// <summary>The type as <paramref name="form" /> changes it.</summary>
    public ReviewTypeView With(ReviewTypeForm form) => this with
    {
        Name = form.Name.Trim(),
        Verdicts = new VerdictNames { Approve = form.ApproveName.Trim(), RequestChanges = form.RequestChangesName.Trim(), Reject = form.RejectName.Trim(), IsRejectHidden = form.IsRejectHidden },
        DefaultReviewer = form.DefaultReviewer,
        DueWorkingDays = form.DueWorkingDays,
        Rule = form.Rule,
        ApprovalsAsked = form.IsCounted ? form.ApprovalsAsked : null,
        IsRequired = form.IsRequired,
        Outcomes = new DecisionNames { RevisionAsked = form.RevisionName.Trim(), Declined = form.DeclineName.Trim(), IsDeclineHidden = form.IsDeclineHidden },
        DeliverableKindId = form.DeliverableKindId,
    };
}
