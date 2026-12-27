using Hasana.Domain.Goals;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Projects;
using Hasana.Domain.Visibility;

namespace Hasana.Application.Goals;

/// <summary>A project or portfolio connected to a goal, as the goal's page lists it to a reader who may read it.</summary>
/// <param name="IsArchived">Whether it is an archived project.</param>
public sealed record ConnectedWorkRow(GoalItem Item, string Name, string TeamName, ItemVisibility Visibility, bool IsArchived, int Weight)
{
    /// <summary>Whether the item counts towards the goal; everything but the weighted Delivery projects of a goal measured from them is related work.</summary>
    public GoalItemCounting Counting { get; init; }

    /// <summary>Whether it is a Delivery project that does not count towards any goal until someone sets its weight.</summary>
    public bool IsKeptOutByWeight { get; init; }

    /// <summary>How the project stands on its Milestones; null for related work.</summary>
    public ProjectMilestoneStanding? Milestones { get; init; }

    /// <summary>The row once its item counts towards the goal.</summary>
    public ConnectedWorkRow Counted() => this with { Counting = GoalItemCounting.Counted };

    /// <summary>The row once its item has <paramref name="weight" />.</summary>
    public ConnectedWorkRow Weighed(int weight) => this with { Weight = weight };

    /// <summary>The row of <paramref name="choice" />, a project or portfolio just connected as <paramref name="kind" /> says, related work until it is <see cref="Counted" />.</summary>
    public static ConnectedWorkRow From(GoalItemChoice choice, GoalItemKind kind) =>
        new(new GoalItem(kind, choice.Id), choice.Name, choice.TeamName ?? string.Empty, ItemVisibility.Public, false, GoalConnection.DEFAULT_WEIGHT);

    /// <summary>The row of <paramref name="connection" />, which connects the project <paramref name="readout" /> holds.</summary>
    public static ConnectedWorkRow From(GoalConnection connection, ConnectedProjectReadout readout) =>
        new(new GoalItem(GoalItemKind.Project, readout.Project.Id), readout.Project.Name, readout.Project.Team.Name, readout.Project.Visibility, readout.Project.IsArchived, connection.Weight)
        {
            Counting = readout.Counting,
            IsKeptOutByWeight = connection.IsRelatedByWeight && readout.Project.Kind == ProjectKind.Delivery,
            Milestones = readout.Milestones,
        };

    /// <summary>The row of <paramref name="connection" />, which connects <paramref name="portfolio" />, whose team is loaded.</summary>
    public static ConnectedWorkRow From(GoalConnection connection, Portfolio portfolio) =>
        new(new GoalItem(GoalItemKind.Portfolio, portfolio.Id), portfolio.Name, portfolio.Team.Name, portfolio.Visibility, false, connection.Weight);
}

/// <summary>What the row of a project adds to its connection: the project, whose team is loaded, whether it counts towards the goal, and how it stands on its Milestones, null for related work.</summary>
public readonly record struct ConnectedProjectReadout(Project Project, GoalItemCounting Counting, ProjectMilestoneStanding? Milestones);
