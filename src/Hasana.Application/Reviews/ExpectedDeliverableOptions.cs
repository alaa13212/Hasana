using Hasana.Application.Filtering;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.TaskTemplates;
using Hasana.Application.Teams;
using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>What the caller picks from for an Expected deliverable of a task, template or Rule: the kinds it offers, and the people, the caller among them, and teams who may approve one.</summary>
public sealed record ExpectedDeliverableOptions(IReadOnlyList<DeliverableKindView> Kinds, IReadOnlyList<PersonSummary> Approvers, IReadOnlyList<TeamSummary> Teams)
{
    /// <summary>Nothing to offer, as when the caller may not change the Expected deliverables of the task.</summary>
    public static ExpectedDeliverableOptions NONE { get; } = new([], [], []);

    /// <summary>Whether whoever asks for the work may be named to approve one.</summary>
    public bool CanNameAsker { get; init; }

    /// <summary>The Template roles whose filler may approve one; none outside a project template.</summary>
    public IReadOnlyList<FilterChoice> Roles { get; init; } = [];

    /// <summary>What <paramref name="readout" /> offers on a task.</summary>
    public static ExpectedDeliverableOptions OnTask(ExpectedOfferReadout readout) =>
        new(readout.Kinds.Select(DeliverableKindView.From).ToList(), readout.Approvers, readout.Teams.Select(TeamSummary.From).ToList());

    /// <summary>What <paramref name="readout" /> offers in a Rule of a project or an Intake.</summary>
    public static ExpectedDeliverableOptions InRule(ExpectedOfferReadout readout) => OnTask(readout) with { CanNameAsker = true };

    /// <summary>What <paramref name="readout" /> offers in a template, with <paramref name="roles" /> as its Template roles.</summary>
    public static ExpectedDeliverableOptions InTemplate(ExpectedOfferReadout readout, IEnumerable<ProjectTemplateRole> roles) =>
        InRule(readout) with { Roles = roles.OrderBy(role => role.Position).Select(FilterChoice.From).ToList() };

    /// <summary>The same without <paramref name="assignee" /> among those who may approve.</summary>
    public ExpectedDeliverableOptions Without(TemplateAssignee assignee) => this with
    {
        Approvers = Approvers.Where(person => person.Id != assignee.PersonId).ToList(),
        Roles = Roles.Where(role => role.Id != assignee.RoleId).ToList(),
    };

    /// <summary>Why the kind or the approver that <paramref name="added" /> names cannot be picked from these; null when both can. The assignee of a task in a template is let through: it may be given to them after they were named.</summary>
    public Refusal? CheckOffered(ExpectedDeliverableValues added)
    {
        if (added.KindId is { } kindId && Kinds.All(kind => kind.Id != kindId))
            return Refusal.UnknownDeliverableKind;

        if (added.Approver is not { } approver || Find(approver) is not null)
            return null;

        return approver.Kind == ExpectedApproverKind.Role ? Refusal.UnknownTemplateRole : Refusal.ReviewReviewerNotAllowed;
    }

    /// <summary>Why one of <paramref name="added" /> cannot be picked from these, as <see cref="CheckOffered(ExpectedDeliverableValues)" /> says; null when each can.</summary>
    public Refusal? CheckOffered(IEnumerable<ExpectedDeliverableValues> added) => added.Select(CheckOffered).FirstOrDefault(refusal => refusal is not null);

    /// <summary>The view of <paramref name="approver" />; null for nobody and for one not offered.</summary>
    public ExpectedApproverView? Find(ExpectedApprover? approver) =>
        Approvers.Select(ExpectedApproverView.From).Concat(Teams.Select(ExpectedApproverView.From)).Concat(Roles.Select(ExpectedApproverView.FromRole))
            .Concat(CanNameAsker ? [ExpectedApproverView.ASKER] : [])
            .FirstOrDefault(offered => offered.Who == approver);
}
