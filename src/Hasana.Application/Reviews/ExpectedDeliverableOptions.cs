using Hasana.Application.Filtering;
using Hasana.Application.People;
using Hasana.Application.TaskTemplates;
using Hasana.Application.Teams;
using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>What the caller picks from for an Expected deliverable of a task or template: the kinds it offers, and the people, the caller among them, and teams who may approve one.</summary>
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

    /// <summary>What <paramref name="readout" /> offers in a template, with <paramref name="roles" /> as its Template roles.</summary>
    public static ExpectedDeliverableOptions InTemplate(ExpectedOfferReadout readout, IEnumerable<ProjectTemplateRole> roles) =>
        OnTask(readout) with { CanNameAsker = true, Roles = roles.OrderBy(role => role.Position).Select(FilterChoice.From).ToList() };

    /// <summary>The same without <paramref name="assignee" /> among those who may approve.</summary>
    public ExpectedDeliverableOptions Without(TemplateAssignee assignee) => this with
    {
        Approvers = Approvers.Where(person => person.Id != assignee.PersonId).ToList(),
        Roles = Roles.Where(role => role.Id != assignee.RoleId).ToList(),
    };

    /// <summary>The view of <paramref name="approver" />; null for nobody and for one not offered.</summary>
    public ExpectedApproverView? Find(ExpectedApprover? approver) =>
        Approvers.Select(ExpectedApproverView.From).Concat(Teams.Select(ExpectedApproverView.From)).Concat(Roles.Select(ExpectedApproverView.FromRole))
            .Concat(CanNameAsker ? [ExpectedApproverView.ASKER] : [])
            .FirstOrDefault(offered => offered.Who == approver);
}
