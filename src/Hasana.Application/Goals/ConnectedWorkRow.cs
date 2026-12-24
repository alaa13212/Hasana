using Hasana.Domain.Goals;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Projects;
using Hasana.Domain.Visibility;

namespace Hasana.Application.Goals;

/// <summary>A project or portfolio connected to a goal, as the goal's page lists it to a reader who may read it.</summary>
/// <param name="IsArchived">Whether it is an archived project.</param>
public sealed record ConnectedWorkRow(GoalItem Item, string Name, string TeamName, ItemVisibility Visibility, bool IsArchived, int Weight)
{
    /// <summary>The row of <paramref name="connection" />, which connects <paramref name="project" />, whose team is loaded.</summary>
    public static ConnectedWorkRow From(GoalConnection connection, Project project) =>
        new(new GoalItem(GoalItemKind.Project, project.Id), project.Name, project.Team.Name, project.Visibility, project.IsArchived, connection.Weight);

    /// <summary>The row of <paramref name="connection" />, which connects <paramref name="portfolio" />, whose team is loaded.</summary>
    public static ConnectedWorkRow From(GoalConnection connection, Portfolio portfolio) =>
        new(new GoalItem(GoalItemKind.Portfolio, portfolio.Id), portfolio.Name, portfolio.Team.Name, portfolio.Visibility, false, connection.Weight);
}
