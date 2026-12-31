namespace Hasana.Domain.Reviews;

/// <summary>What the request for a deliverable needs while the assignee whose own work it is stalls it: how many Approves, and the ids of the reviewers who gave one or whose objection to an earlier round stands.</summary>
public sealed record StalledRequest(int ApprovalsNeeded, IReadOnlyList<long> CertainIds)
{
    /// <summary>Whether <paramref name="terms" />, asked instead, would need fewer Approves.</summary>
    public bool IsMoreThan(DeliverableTerms terms)
    {
        int slots = terms.ReviewerIds.Count + (terms.TeamId is null ? 0 : 1);
        int byRule = Math.Min(slots, VerdictRule.ApprovalsNeeded(new ApprovalTerms(terms.Rule, slots, terms.ApprovalsAsked)));
        return Math.Max(byRule, terms.ReviewerIds.Count(id => CertainIds.Contains(id) || terms.RequiredIds.Contains(id))) < ApprovalsNeeded;
    }
}
