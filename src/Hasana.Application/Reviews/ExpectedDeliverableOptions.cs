using Hasana.Application.People;
using Hasana.Application.Teams;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>What the caller picks from for an Expected deliverable of a task: the kinds it offers, and the people, the caller among them, and teams who may approve one.</summary>
public sealed record ExpectedDeliverableOptions(IReadOnlyList<DeliverableKindView> Kinds, IReadOnlyList<PersonSummary> Approvers, IReadOnlyList<TeamSummary> Teams)
{
    /// <summary>Nothing to offer, as when the caller may not change the Expected deliverables of the task.</summary>
    public static ExpectedDeliverableOptions NONE { get; } = new([], [], []);

    /// <summary>The view of <paramref name="approver" />; null for nobody and for one not offered.</summary>
    public ExpectedApproverView? Find(ExpectedApprover? approver) =>
        Approvers.Select(ExpectedApproverView.From).Concat(Teams.Select(ExpectedApproverView.From)).FirstOrDefault(offered => offered.Who == approver);
}
