using Hasana.Domain.GitHub;

namespace Hasana.Domain.Reviews;

/// <summary>What is asked of a deliverable: its name, whether it is optional, its reviewers, those among them a project rule requires, the approval rule and an unrouted team, and whether a Review type names it, the link it carries (null keeps the one it has), and the pull request it is, null for any other.</summary>
public sealed record DeliverableTerms(string Name, bool IsOptional, IReadOnlyList<long> ReviewerIds, IReadOnlyList<long> RequiredIds, ApprovalRule Rule, int? ApprovalsAsked, long? TeamId = null, bool IsTyped = false, string? Link = null, PullRequestAddress? Pull = null);
