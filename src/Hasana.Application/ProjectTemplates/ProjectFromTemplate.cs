namespace Hasana.Application.ProjectTemplates;

/// <summary>A project made from a project template, with what the template names that was left out of it.</summary>
/// <param name="LeftOutPortfolios">The names of the portfolios the caller may read and not change.</param>
/// <param name="PrivatePortfolioCount">How many portfolios the caller may not read were left out.</param>
public sealed record ProjectFromTemplate(long ProjectId, IReadOnlyList<string> LeftOutMembers, IReadOnlyList<string> LeftOutPortfolios, int PrivatePortfolioCount)
{
    /// <summary>The names of the people who fill a Template role and may not read the project; its Overview does not show them.</summary>
    public IReadOnlyList<string> LeftOutRolePeople { get; init; } = [];

    /// <summary>Whether the project starts with the usual review rules in place of those of the template, which the caller may not set there.</summary>
    public bool HasUsualReviewRules { get; init; }

    /// <summary>The names of the template's required reviewers who are deactivated, and so are not required in the project.</summary>
    public IReadOnlyList<string> LeftOutReviewers { get; init; } = [];

    /// <summary>The names of the Forms whose place named a Template role that no team fills; they send to nobody yet.</summary>
    public IReadOnlyList<string> FormsWithoutTeam { get; init; } = [];

    /// <summary>The names of the Rules that name something they cannot use, such as a Template role nobody filled.</summary>
    public IReadOnlyList<string> RulesToFix { get; init; } = [];

    /// <summary>The names of the Task templates that came along without everything they hold, or with a task given to nobody because the person who fills its Template role works in no team.</summary>
    public IReadOnlyList<string> PartialTaskTemplates { get; init; } = [];

    /// <summary>The names of the Template roles nobody was named for, in order; the project is whole without them.</summary>
    public IReadOnlyList<string> SkippedRoles { get; init; } = [];

    /// <summary>Whether the project holds everything the template names.</summary>
    public bool IsWhole => PrivatePortfolioCount == 0 && !HasUsualReviewRules
                                                      && new[] { LeftOutMembers, LeftOutPortfolios, LeftOutRolePeople, LeftOutReviewers, FormsWithoutTeam, RulesToFix, PartialTaskTemplates }.All(names => names.Count == 0);

    /// <summary>The project with <paramref name="projectId" />, made without what <paramref name="leftOut" /> names.</summary>
    public static ProjectFromTemplate From(long projectId, ProjectFromTemplateReadout leftOut) => new(projectId, leftOut.Members, leftOut.Portfolios, leftOut.PrivatePortfolioCount)
    {
        LeftOutRolePeople = leftOut.RolePeople,
        HasUsualReviewRules = leftOut.HasUsualReviewRules,
        LeftOutReviewers = leftOut.Reviewers,
        FormsWithoutTeam = leftOut.FormsWithoutTeam,
        RulesToFix = leftOut.RulesToFix,
        PartialTaskTemplates = leftOut.PartialTaskTemplates,
        SkippedRoles = leftOut.SkippedRoles,
    };
}
