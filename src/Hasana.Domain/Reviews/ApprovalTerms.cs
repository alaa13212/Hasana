namespace Hasana.Domain.Reviews;

/// <summary>A review's approval rule, how many reviewers it has and, for <see cref="ApprovalRule.AtLeast" />, the number of Approves named.</summary>
public readonly record struct ApprovalTerms(ApprovalRule Rule, int ReviewerCount, int? ApprovalsAsked);
