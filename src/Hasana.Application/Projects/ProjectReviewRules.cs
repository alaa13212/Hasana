using Hasana.Application.People;

namespace Hasana.Application.Projects;

/// <summary>A project's rules for the Work reviews of its tasks, its required reviewers by name, and whether the caller may change them.</summary>
public sealed record ProjectReviewRules(bool ShouldCompleteOnApproval, bool ShouldCountStaleApprovals, IReadOnlyList<PersonSummary> RequiredReviewers, bool CanEdit, bool ShouldRequireMerge = false);
