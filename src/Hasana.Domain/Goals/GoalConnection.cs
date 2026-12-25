using System.Linq.Expressions;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Projects;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Goals;

/// <summary>A sub-goal, project or portfolio connected to a goal, the goal listing them in the order they were connected.</summary>
[Index(nameof(GoalId), nameof(SubgoalId), IsUnique = true)]
[Index(nameof(GoalId), nameof(ProjectId), IsUnique = true)]
[Index(nameof(GoalId), nameof(PortfolioId), IsUnique = true)]
public sealed class GoalConnection
{
    /// <summary>The weight an item has until someone sets another.</summary>
    public const int DEFAULT_WEIGHT = 1;

    /// <summary>The largest weight someone may set; the smallest is 1.</summary>
    public const int MAX_WEIGHT = 100;

    /// <summary>The weight of an item an import brought as related work: it never counts until someone sets another.</summary>
    public const int RELATED_WEIGHT = 0;

    public long Id { get; set; }

    /// <summary>The id of the goal the item is connected to.</summary>
    public long GoalId { get; set; }

    /// <summary>The id of the goal that sits under <see cref="Goal" />; null when the item is no goal.</summary>
    public long? SubgoalId { get; set; }

    /// <summary>The id of the project; null when the item is no project.</summary>
    public long? ProjectId { get; set; }

    /// <summary>The id of the portfolio; null when the item is no portfolio.</summary>
    public long? PortfolioId { get; set; }

    /// <summary>What is connected.</summary>
    public GoalItem Item =>
        SubgoalId is { } subgoalId ? new GoalItem(GoalItemKind.Goal, subgoalId)
        : ProjectId is { } projectId ? new GoalItem(GoalItemKind.Project, projectId)
        : new GoalItem(GoalItemKind.Portfolio, PortfolioId!.Value);

    /// <summary>How much the item counts beside the others connected to the goal, a whole number from 1 to <see cref="MAX_WEIGHT" />, or <see cref="RELATED_WEIGHT" />.</summary>
    public int Weight { get; set; } = DEFAULT_WEIGHT;

    /// <summary>Whether the item is kept from counting towards the goal by its weight.</summary>
    public bool IsRelatedByWeight => Weight == RELATED_WEIGHT;

    public Goal Goal { get; set; } = null!;

    public Goal? Subgoal { get; set; }

    public Project? Project { get; set; }

    public Portfolio? Portfolio { get; set; }

    /// <summary><paramref name="item" /> connected to the goal with <paramref name="goalId" />.</summary>
    public static GoalConnection Of(long goalId, GoalItem item) => new() { GoalId = goalId, SubgoalId = item.SubgoalId, ProjectId = item.ProjectId, PortfolioId = item.PortfolioId };

    /// <summary>Whether a connection is that of <paramref name="item" /> to the goal with <paramref name="goalId" />.</summary>
    public static Expression<Func<GoalConnection, bool>> Connects(long goalId, GoalItem item)
    {
        long? subgoalId = item.SubgoalId;
        long? projectId = item.ProjectId;
        long? portfolioId = item.PortfolioId;
        return connection => connection.GoalId == goalId && connection.SubgoalId == subgoalId && connection.ProjectId == projectId && connection.PortfolioId == portfolioId;
    }
}
