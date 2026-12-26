using Hasana.Application.Portfolios;
using Hasana.Application.Projects;
using Hasana.Domain.Visibility;

namespace Hasana.Application.HomePages;

/// <summary>A project as the Projects Widget lists it; <c>LatestUpdate</c> is null when none was posted, and <c>IsStatusLate</c> tells whether a Status update is late.</summary>
public sealed record WidgetProjectRow(
    long ProjectId,
    string Name,
    ItemVisibility Visibility,
    string TeamName,
    ProjectHeadline Headline,
    PortfolioProjectFacts Facts,
    StatusUpdateSummary? LatestUpdate,
    bool IsStatusLate)
{
    /// <summary>The row of the project of <paramref name="readout" />, with what its Status updates say.</summary>
    public static WidgetProjectRow From(PortfolioProjectReadout readout, WidgetProjectStatus status) =>
        new(readout.Project.Id, readout.Project.Name, readout.Project.Visibility, readout.Project.Team.Name, readout.Headline, readout.Facts, status.LatestUpdate, status.IsLate);
}

/// <summary>What a project's Status updates say: the latest, null for none, and whether the next one is late.</summary>
public readonly record struct WidgetProjectStatus(StatusUpdateSummary? LatestUpdate, bool IsLate);
