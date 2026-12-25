using Hasana.Application.Goals;
using Hasana.Domain.Goals;

namespace Hasana.Infrastructure.Goals;

/// <summary>Reads the goals that projects and portfolios are connected to, as far as the caller may read them, the period that ends first leading, then by name.</summary>
internal interface IConnectedGoalReader
{
    /// <summary>The goals <paramref name="item" /> is connected to, with how far each is.</summary>
    Task<IReadOnlyList<GoalRow>> ReadAsync(GoalItem item, CancellationToken cancellationToken);

    /// <summary>The goals of each project and portfolio that the portfolio with <paramref name="portfolioId" /> lists.</summary>
    Task<ILookup<GoalItem, GoalSummary>> ReadListedInAsync(long portfolioId, CancellationToken cancellationToken);
}
