using Hasana.Application.People;
using Hasana.Domain.Projects;

namespace Hasana.Application.Projects;

/// <summary>A project's rules for the Work reviews of its tasks, its required reviewers by name, and whether the caller may change them.</summary>
public sealed record ProjectReviewRules(bool ShouldCompleteOnApproval, bool ShouldCountStaleApprovals, IReadOnlyList<PersonSummary> RequiredReviewers, bool CanEdit, bool ShouldRequireMerge = false)
{
    /// <summary>The ids of those among <see cref="RequiredReviewers" /> who can no longer review in the project.</summary>
    public IReadOnlyList<long> UnableReviewerIds { get; init; } = [];

    /// <summary>The <paramref name="rules" /> with what was read beside them.</summary>
    public static ProjectReviewRules From(ReviewRules rules, ReviewRulesReadout readout) =>
        new(rules.ShouldCompleteOnApproval, rules.ShouldCountStaleApprovals, PersonSummary.ByName(readout.RequiredReviewers), readout.CanEdit, rules.ShouldRequireMerge) { UnableReviewerIds = readout.UnableReviewerIds };

    /// <summary>The rules as <paramref name="form" /> changes them, its reviewers named by <paramref name="people" />.</summary>
    public ProjectReviewRules With(ReviewRulesForm form, IReadOnlyList<PersonSummary> people) => this with
    {
        ShouldCompleteOnApproval = form.ShouldCompleteOnApproval,
        ShouldCountStaleApprovals = form.ShouldCountStaleApprovals,
        ShouldRequireMerge = form.ShouldRequireMerge,
        RequiredReviewers = RequiredReviewers.Concat(people).DistinctBy(person => person.Id).Where(person => form.RequiredReviewerIds.Contains(person.Id)).ToList(),
    };
}
