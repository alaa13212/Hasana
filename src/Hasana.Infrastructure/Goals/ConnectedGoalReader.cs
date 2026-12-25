using Hasana.Application.Calendar;
using Hasana.Application.Goals;
using Hasana.Application.Visibility;
using Hasana.Domain.Goals;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Goals;

internal sealed class ConnectedGoalReader(HasanaDbContext db, IVisibility visibility, IGoalTrees trees, IWorkingCalendarService calendars, TimeProvider clock) : IConnectedGoalReader
{
    public async Task<IReadOnlyList<GoalRow>> ReadAsync(GoalItem item, CancellationToken cancellationToken)
    {
        long? projectId = item.ProjectId;
        long? portfolioId = item.PortfolioId;
        List<GoalSummary> goals = await ReadGoalsAsync(db.GoalConnections.Where(connection => connection.ProjectId == projectId && connection.PortfolioId == portfolioId), cancellationToken);
        if (goals.Count == 0)
            return [];

        GoalTree tree = await trees.ReadAsync(goals.Select(goal => goal.Id).ToList(), cancellationToken);
        return goals.Select(goal => GoalRow.From(goal, tree.StandingOf(goal.Id))).ToList();
    }

    public async Task<ILookup<GoalItem, GoalSummary>> ReadListedInAsync(long portfolioId, CancellationToken cancellationToken)
    {
        IQueryable<PortfolioItem> items = db.PortfolioItems.Where(item => item.PortfolioId == portfolioId);
        IQueryable<GoalConnection> connected = db.GoalConnections.Where(connection =>
            items.Any(item => (item.ProjectId != null && item.ProjectId == connection.ProjectId) || (item.NestedPortfolioId != null && item.NestedPortfolioId == connection.PortfolioId)));
        List<GoalSummary> goals = await ReadGoalsAsync(connected, cancellationToken);
        List<GoalConnection> connections = goals.Count == 0 ? [] : await connected.AsNoTracking().ToListAsync(cancellationToken);
        return goals.Join(connections, goal => goal.Id, connection => connection.GoalId, (goal, connection) => (goal, connection)).ToLookup(pair => pair.connection.Item, pair => pair.goal);
    }

    /// <summary>The goals of <paramref name="connections" /> the caller may read, in the order a list shows them.</summary>
    private async Task<List<GoalSummary>> ReadGoalsAsync(IQueryable<GoalConnection> connections, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        DateOnly today = (await calendars.ReadCalendarAsync(clock, cancellationToken)).Today;
        return await db.Goals.AsNoTracking().Where(scope.Goals).Where(goal => connections.Any(connection => connection.GoalId == goal.Id)).InListOrder()
            .Select(GoalSummary.ReadOn(today)).ToListAsync(cancellationToken);
    }
}
