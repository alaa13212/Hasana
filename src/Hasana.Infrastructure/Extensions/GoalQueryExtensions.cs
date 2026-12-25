using Hasana.Domain.Goals;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

internal static class GoalQueryExtensions
{
    /// <summary>The goals in the order a list shows them: the period that ends first leading, then by name.</summary>
    public static IQueryable<Goal> InListOrder(this IQueryable<Goal> goals) => goals.OrderBy(goal => goal.Period.EndsOn).ThenBy(goal => goal.Name).ThenBy(goal => goal.Id);

    /// <summary>How many of <paramref name="counted" /> sit right under each of the goals with <paramref name="goalIds" />, by its id; a goal with none is left out.</summary>
    public static Task<Dictionary<long, int>> CountSubgoalsAsync(this HasanaDbContext db, IReadOnlyCollection<long> goalIds, IQueryable<Goal> counted, CancellationToken cancellationToken) =>
        db.GoalConnections.Where(connection => goalIds.Contains(connection.GoalId) && counted.Any(goal => goal.Id == connection.SubgoalId))
            .GroupBy(connection => connection.GoalId).Select(under => new { GoalId = under.Key, Count = under.Count() })
            .ToDictionaryAsync(under => under.GoalId, under => under.Count, cancellationToken);
}
