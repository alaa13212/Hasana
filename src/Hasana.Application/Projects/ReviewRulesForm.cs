namespace Hasana.Application.Projects;

/// <summary>What setting a project's review rules asks: the project and each rule as it should stand.</summary>
public sealed class ReviewRulesForm
{
    public long ProjectId { get; set; }

    /// <summary>Whether an approved review completes its task.</summary>
    public bool ShouldCompleteOnApproval { get; set; } = true;

    /// <summary>Whether an Approve still counts once its deliverable is submitted again.</summary>
    public bool ShouldCountStaleApprovals { get; set; }

    /// <summary>Whether a pull request deliverable counts as approved only once it is merged.</summary>
    public bool ShouldRequireMerge { get; set; }

    /// <summary>The ids of the people every review takes an Approve from.</summary>
    public IReadOnlyList<long> RequiredReviewerIds { get; set; } = [];
}
