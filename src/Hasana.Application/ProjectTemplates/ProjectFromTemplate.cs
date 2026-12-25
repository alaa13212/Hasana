namespace Hasana.Application.ProjectTemplates;

/// <summary>A project made from a project template, with what the template names that was left out of it.</summary>
/// <param name="LeftOutPortfolios">The names of the portfolios the caller may read and not change.</param>
/// <param name="PrivatePortfolioCount">How many portfolios the caller may not read were left out.</param>
public sealed record ProjectFromTemplate(long ProjectId, IReadOnlyList<string> LeftOutMembers, IReadOnlyList<string> LeftOutPortfolios, int PrivatePortfolioCount)
{
    /// <summary>The names of the people who fill a Template role and may not read the project, so are not on its Overview.</summary>
    public IReadOnlyList<string> LeftOutRolePeople { get; init; } = [];

    /// <summary>Whether the project starts with the usual review rules, those of the template not being the caller's to set there.</summary>
    public bool HasUsualReviewRules { get; init; }

    /// <summary>The names of the Forms whose place named a Template role that no team fills, so they send to nobody yet.</summary>
    public IReadOnlyList<string> FormsWithoutTeam { get; init; } = [];

    /// <summary>The names of the Rules that name something they cannot use, such as a Template role nobody filled.</summary>
    public IReadOnlyList<string> RulesToFix { get; init; } = [];

    /// <summary>The names of the Task templates that came along without everything they hold.</summary>
    public IReadOnlyList<string> PartialTaskTemplates { get; init; } = [];

    /// <summary>Whether the project holds everything the template names.</summary>
    public bool IsWhole => PrivatePortfolioCount == 0 && !HasUsualReviewRules
                                                      && new[] { LeftOutMembers, LeftOutPortfolios, LeftOutRolePeople, FormsWithoutTeam, RulesToFix, PartialTaskTemplates }.All(names => names.Count == 0);
}
