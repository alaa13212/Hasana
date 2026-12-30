using Hasana.Application.Portfolios;
using Hasana.Application.Projects;

namespace Hasana.Application.HomePages;

/// <summary>A project as the Projects Widget lists it; <c>LatestUpdate</c> is null when none was posted.</summary>
public sealed record WidgetProjectRow(
    long ProjectId,
    string Name,
    string TeamName,
    ProjectHeadline Headline,
    PortfolioProjectFacts Facts,
    StatusUpdateSummary? LatestUpdate)
{
    /// <summary>The row of the project of <paramref name="readout" />, with its latest Status update, null for none.</summary>
    public static WidgetProjectRow From(PortfolioProjectReadout readout, StatusUpdateSummary? latestUpdate) =>
        new(readout.Project.Id, readout.Project.Name, readout.Project.Team.Name, readout.Headline, readout.Facts, latestUpdate);
}
