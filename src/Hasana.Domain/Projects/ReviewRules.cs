namespace Hasana.Domain.Projects;

/// <summary>How the Work reviews of a project's tasks count, as the properties of <see cref="Project" /> with these names say.</summary>
public readonly record struct ReviewRules(bool ShouldCompleteOnApproval, bool ShouldCountStaleApprovals, bool ShouldRequireMerge)
{
    /// <summary>What a new project starts with.</summary>
    public static readonly ReviewRules USUAL = new(ShouldCompleteOnApproval: true, ShouldCountStaleApprovals: false, ShouldRequireMerge: false);
}
