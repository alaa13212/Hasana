using Hasana.Application.People;
using Hasana.Domain.Projects;

namespace Hasana.Application.Projects;

/// <summary>A project's rules for the Work reviews of its tasks, its required reviewers by name, and whether the caller may change them.</summary>
public sealed record ProjectReviewRules(bool ShouldCompleteOnApproval, bool ShouldCountStaleApprovals, IReadOnlyList<PersonSummary> RequiredReviewers, bool CanEdit, bool ShouldRequireMerge = false)
{
    /// <summary>The <paramref name="rules" /> with what was read beside them.</summary>
    public static ProjectReviewRules From(ReviewRules rules, ReviewRulesReadout readout) =>
        new(rules.ShouldCompleteOnApproval, rules.ShouldCountStaleApprovals, PersonSummary.ByName(readout.RequiredReviewers), readout.CanEdit, rules.ShouldRequireMerge);
}
