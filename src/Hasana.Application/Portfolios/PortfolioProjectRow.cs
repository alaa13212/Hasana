using Hasana.Application.Goals;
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
    IReadOnlyList<PortfolioFieldAnswer> Values) : IPortfolioRow
{
    /// <summary>Whether the project is a Delivery project that is completed, which the portfolio's page hides unless completed projects are shown or its filter asks for them.</summary>
    public bool IsCompletedDelivery => Headline is { Kind: ProjectKind.Delivery, IsCompleted: true };

    /// <summary>The id of the team that owns the project.</summary>
    public long TeamId { get; init; }

    /// <summary>Whether the reader works on the project, which lets them change its owner, dates and status.</summary>
    public bool CanEdit { get; init; }

    /// <summary>The goals it is connected to that the reader may read, the period that ends first leading, then by name.</summary>
    public IReadOnlyList<GoalSummary> Goals { get; init; } = [];

    /// <summary>Whether <paramref name="column" /> applies to a project of this kind.</summary>
    public bool IsColumnApplicable(PortfolioColumn column) =>
        Headline.Kind == ProjectKind.Delivery
        || column is not (PortfolioColumn.MilestoneProgress or PortfolioColumn.LastStatusUpdate or PortfolioColumn.StartDate or PortfolioColumn.NextMilestone);

    /// <summary>The row once <paramref name="form" /> sets one of its values.</summary>
    public PortfolioProjectRow With(PortfolioFieldValueForm form) => this with { Values = PortfolioFieldAnswer.With(Values, form) };

    /// <summary>The row of <paramref name="listing" /> with what <paramref name="readout" /> holds of its project.</summary>
    public static PortfolioProjectRow From(PortfolioListing listing, PortfolioProjectReadout readout) =>
        new(listing.Item.Id, readout.Project.Id, readout.Project.Name, readout.Project.Visibility, readout.Project.Team.Name, readout.Headline, readout.Facts,
            listing.Item.Values.Select(PortfolioFieldAnswer.From).ToList())
        {
            TeamId = readout.Project.TeamId,
            CanEdit = listing.CanEdit,
            Goals = listing.Goals,
        };

    /// <summary>The row of <paramref name="project" /> just added, which the portfolio lists by no id yet.</summary>
    public static PortfolioProjectRow FromAdded(ProjectSummary project) =>
        new(0, project.Id, project.Name, project.Visibility, project.TeamName, ProjectHeadline.From(project), PortfolioProjectFacts.From(project), [])
        {
            TeamId = project.TeamId,
            CanEdit = project.CanEdit,
        };

    /// <summary>The row once <paramref name="edit" /> is made to its project.</summary>
    public PortfolioProjectRow With(ProjectEditBase edit) => this with { Headline = Headline.With(edit), Facts = Facts.With(edit) };
}

/// <summary>What a project's row in a portfolio shows of the project: the project, whose team is loaded, its headline and what its columns say.</summary>
public sealed record PortfolioProjectReadout(Project Project, ProjectHeadline Headline, PortfolioProjectFacts Facts);
