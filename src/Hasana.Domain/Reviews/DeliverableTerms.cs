namespace Hasana.Domain.Reviews;

/// <summary>What is asked of a deliverable: its name, whether it is optional, its reviewers, those among them a project rule requires, and the approval rule.</summary>
public sealed record DeliverableTerms(string Name, bool IsOptional, IReadOnlyList<long> ReviewerIds, IReadOnlyList<long> RequiredIds, ApprovalRule Rule, int? ApprovalsAsked);
