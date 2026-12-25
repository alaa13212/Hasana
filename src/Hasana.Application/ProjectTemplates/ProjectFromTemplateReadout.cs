namespace Hasana.Application.ProjectTemplates;

/// <summary>What was left out of a project made from a project template, by name. <paramref name="Portfolios" /> are those the caller may read and not change.</summary>
/// <param name="PrivatePortfolioCount">How many portfolios the caller may not read were left out.</param>
public readonly record struct ProjectFromTemplateReadout(IReadOnlyList<string> Members, IReadOnlyList<string> Portfolios, int PrivatePortfolioCount)
{
    /// <summary>The people who fill a Template role and may not read the project.</summary>
    public required IReadOnlyList<string> RolePeople { get; init; }

    /// <summary>Whether the review rules of the template were not the caller's to set there.</summary>
    public required bool HasUsualReviewRules { get; init; }

    /// <summary>The required reviewers of the template who are deactivated.</summary>
    public required IReadOnlyList<string> Reviewers { get; init; }

    /// <summary>The Forms that send to nobody yet.</summary>
    public required IReadOnlyList<string> FormsWithoutTeam { get; init; }

    /// <summary>The Rules that name something they cannot use.</summary>
    public required IReadOnlyList<string> RulesToFix { get; init; }

    /// <summary>The Task templates that came along without everything they hold, or with a task given to nobody because of who fills its Template role.</summary>
    public required IReadOnlyList<string> PartialTaskTemplates { get; init; }

    /// <summary>The Template roles nobody was named for, in order.</summary>
    public required IReadOnlyList<string> SkippedRoles { get; init; }
}
