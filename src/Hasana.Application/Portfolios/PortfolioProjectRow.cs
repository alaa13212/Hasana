using Hasana.Application.Projects;
using Hasana.Domain.Projects;
using Hasana.Domain.Visibility;

namespace Hasana.Application.Portfolios;

/// <summary>A project a portfolio lists, as its row shows it to a reader who may read the project.</summary>
public sealed record PortfolioProjectRow(long ProjectId, string Name, ItemVisibility Visibility, string TeamName, ProjectHeadline Headline)
{
    /// <summary>The row of <paramref name="project" />, whose team is loaded, with its <paramref name="headline" />.</summary>
    public static PortfolioProjectRow From(Project project, ProjectHeadline headline) => new(project.Id, project.Name, project.Visibility, project.Team.Name, headline);
}
