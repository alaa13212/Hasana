using Hasana.Domain.Projects;

namespace Hasana.Application.Projects;

/// <summary>What setting a project's review rules asks: the project and each rule as it should stand.</summary>
public sealed class ReviewRulesForm
{
    public long ProjectId { get; set; }

    /// <summary>Whether an approved review completes its task.</summary>
    public bool ShouldCompleteOnApproval { get; set; } = ReviewRules.USUAL.ShouldCompleteOnApproval;

    /// <summary>Whether an Approve still counts once its deliverable is submitted again.</summary>
    public bool ShouldCountStaleApprovals { get; set; }

    /// <summary>Whether a pull request deliverable counts as approved only once it is merged.</summary>
    public bool ShouldRequireMerge { get; set; }

    /// <summary>The ids of the people every review takes an Approve from.</summary>
    public IReadOnlyList<long> RequiredReviewerIds { get; set; } = [];

    /// <summary>The form that leaves the <paramref name="rules" /> of the project with <paramref name="projectId" /> as they stand.</summary>
    public static ReviewRulesForm Of(long projectId, ProjectReviewRules rules) => new()
    {
        ProjectId = projectId,
        ShouldCompleteOnApproval = rules.ShouldCompleteOnApproval,
        ShouldCountStaleApprovals = rules.ShouldCountStaleApprovals,
        ShouldRequireMerge = rules.ShouldRequireMerge,
        RequiredReviewerIds = rules.RequiredReviewers.Select(person => person.Id).ToList(),
    };

    /// <summary>How the reviews count by the answers.</summary>
    public ReviewRules ToRules() => new(ShouldCompleteOnApproval, ShouldCountStaleApprovals, ShouldRequireMerge);

    /// <summary>Takes over what changed between <paramref name="before" /> and <paramref name="now" />, keeping every answer that differs from <paramref name="before" />.</summary>
    public void Follow(ReviewRulesForm before, ReviewRulesForm now)
    {
        List<long> dropped = before.RequiredReviewerIds.Except(now.RequiredReviewerIds).ToList();
        IEnumerable<long> added = now.RequiredReviewerIds.Except(before.RequiredReviewerIds);
        RequiredReviewerIds = RequiredReviewerIds.Except(dropped).Union(added).ToList();
        ProjectId = now.ProjectId;
        if (ShouldCompleteOnApproval == before.ShouldCompleteOnApproval)
            ShouldCompleteOnApproval = now.ShouldCompleteOnApproval;

        if (ShouldCountStaleApprovals == before.ShouldCountStaleApprovals)
            ShouldCountStaleApprovals = now.ShouldCountStaleApprovals;

        if (ShouldRequireMerge == before.ShouldRequireMerge)
            ShouldRequireMerge = now.ShouldRequireMerge;
    }
}
