namespace Hasana.Application.ProjectTemplates;

/// <summary>A project made from a project template, with what the template names that was left out of it.</summary>
/// <param name="LeftOutPortfolios">The names of the portfolios the caller may read and not change.</param>
/// <param name="PrivatePortfolioCount">How many portfolios the caller may not read were left out.</param>
public sealed record ProjectFromTemplate(long ProjectId, IReadOnlyList<string> LeftOutMembers, IReadOnlyList<string> LeftOutPortfolios, int PrivatePortfolioCount)
{
    /// <summary>Whether the project holds everything the template names.</summary>
    public bool IsWhole => LeftOutMembers.Count == 0 && LeftOutPortfolios.Count == 0 && PrivatePortfolioCount == 0;
}
