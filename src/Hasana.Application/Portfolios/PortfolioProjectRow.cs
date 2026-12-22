using Hasana.Application.Projects;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Projects;
using Hasana.Domain.Visibility;

namespace Hasana.Application.Portfolios;

/// <summary>A project a portfolio lists, as its row shows it to a reader who may read the project, with the values of the portfolio's fields it has.</summary>
/// <param name="ItemId">The id by which the portfolio lists the project.</param>
public sealed record PortfolioProjectRow(
    long ItemId,
    long ProjectId,
    string Name,
    ItemVisibility Visibility,
    string TeamName,
    ProjectHeadline Headline,
    PortfolioProjectFacts Facts,
    IReadOnlyList<PortfolioFieldAnswer> Values)
{
    /// <summary>Whether the project is a Delivery project that is completed, which the portfolio's page hides until Show completed is on.</summary>
    public bool IsCompletedDelivery => Headline is { Kind: ProjectKind.Delivery, IsCompleted: true };

    /// <summary>Whether <paramref name="column" /> can say anything of a project of this kind: a Backlog has no Milestones, Status updates or start date.</summary>
    public bool IsToldBy(PortfolioColumn column) =>
        Headline.Kind == ProjectKind.Delivery
        || column is not (PortfolioColumn.MilestoneProgress or PortfolioColumn.LastStatusUpdate or PortfolioColumn.StartDate or PortfolioColumn.NextMilestone);

    /// <summary>The row of <paramref name="item" />, whose values are loaded, with what <paramref name="readout" /> holds of its project.</summary>
    public static PortfolioProjectRow From(PortfolioItem item, PortfolioProjectReadout readout) =>
        new(item.Id, readout.Project.Id, readout.Project.Name, readout.Project.Visibility, readout.Project.Team.Name, readout.Headline, readout.Facts,
            item.Values.Select(PortfolioFieldAnswer.From).ToList());
}

/// <summary>What a project's row in a portfolio shows of the project: the project, whose team is loaded, its headline and what its columns say.</summary>
public sealed record PortfolioProjectReadout(Project Project, ProjectHeadline Headline, PortfolioProjectFacts Facts);
