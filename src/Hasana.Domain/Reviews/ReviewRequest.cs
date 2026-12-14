namespace Hasana.Domain.Reviews;

/// <summary>What an Author asks for: the reviewers, an unrouted team, the approval rule and, for <see cref="ApprovalRule.AtLeast" />, the number of Approves.</summary>
public sealed record ReviewRequest(long AuthorId, IReadOnlyList<long> ReviewerIds, ApprovalRule Rule, int? ApprovalsAsked, long? TeamId = null);
