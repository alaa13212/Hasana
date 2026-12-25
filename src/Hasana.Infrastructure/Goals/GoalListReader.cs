using System.Linq.Expressions;
using Hasana.Application.Extensions;
using Hasana.Application.Goals;
using Hasana.Application.People;
using Hasana.Application.SignIn;
using Hasana.Application.Visibility;
using Hasana.Domain.Extensions;
using Hasana.Domain.Goals;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Goals;

internal sealed class GoalListReader(HasanaDbContext db, IVisibility visibility, IGoalTrees trees, ICurrentSession session) : IGoalListReader
{
    public async Task<GoalList> ReadAsync(GoalsQuery query, DateOnly today, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<Goal> readable = db.Goals.AsNoTracking().Where(scope.Goals);
        IQueryable<Goal> all = InScope(readable, query);
        Narrowing narrowing = new(query, today);
        ListedAmong among = new(readable, narrowing.Of(readable), today);
        IQueryable<Goal> passing = among.Passing;
        IQueryable<Goal> matches = narrowing.Of(all);
        List<long> topIds = await matches.Where(goal => !db.GoalConnections.Any(connection => connection.SubgoalId == goal.Id && matches.Any(parent => parent.Id == connection.GoalId)))
            .Select(goal => goal.Id).ToListAsync(cancellationToken);
        long[] openedIds = query.OpenedIds.Distinct().ToArray();
        List<GoalConnection> opened = openedIds.Length == 0 ? [] : await db.GoalConnections.AsNoTracking()
            .Where(connection => openedIds.Contains(connection.GoalId) && readable.Any(goal => goal.Id == connection.GoalId) && passing.Any(goal => goal.Id == connection.SubgoalId))
            .ToListAsync(cancellationToken);
        IReadOnlyList<GoalListRow> rows = await ReadRowsAsync([.. topIds, .. opened.Select(connection => connection.SubgoalId!.Value)], among, cancellationToken);
        return new GoalList(rows.Where(row => topIds.Contains(row.Goal.Id)).ToList(),
            opened.GroupBy(connection => connection.GoalId).Select(under => new OpenedGoal(under.Key, rows.Where(row => under.Any(connection => connection.SubgoalId == row.Goal.Id)).ToList())).ToList(),
            await ReadPeriodsAsync(all, cancellationToken),
            PersonSummary.ByName(await db.People.AsNoTracking().Where(person => all.Any(goal => goal.OwnerId == person.Id)).ToListAsync(cancellationToken)));
    }

    /// <summary>The Goal periods of <paramref name="goals" />, each once, the first to start leading and the longest of those that start together last.</summary>
    private static async Task<IReadOnlyList<GoalPeriod>> ReadPeriodsAsync(IQueryable<Goal> goals, CancellationToken cancellationToken) =>
        (await goals.Select(goal => new { goal.Period.Kind, goal.Period.Number, goal.Period.StartsOn, goal.Period.EndsOn }).Distinct()
            .OrderBy(period => period.StartsOn).ThenBy(period => period.EndsOn).ThenByDescending(period => period.Number).ToListAsync(cancellationToken))
        .Select(period => new GoalPeriod(period.Kind, period.Number, period.StartsOn, period.EndsOn)).ToList();

    /// <summary>Those of <paramref name="readable" /> whose list <paramref name="query" /> asks for.</summary>
    private IQueryable<Goal> InScope(IQueryable<Goal> readable, GoalsQuery query)
    {
        long callerId = session.RequirePersonId();
        return query.Scope switch
        {
            GoalScope.Team => readable.Where(goal => goal.TeamId == query.TeamId),
            GoalScope.Mine => readable.Where(goal => goal.OwnerId == callerId),
            _ => readable.Where(goal => goal.TeamId == null),
        };
    }

    /// <summary>The rows of the goals with <paramref name="ids" />, in the order a list shows them, with how many of <paramref name="among" /> sit under each.</summary>
    private async Task<IReadOnlyList<GoalListRow>> ReadRowsAsync(long[] ids, ListedAmong among, CancellationToken cancellationToken)
    {
        List<GoalSummary> goals = await among.Readable.Where(goal => ids.Contains(goal.Id)).InListOrder().Select(GoalSummary.ReadOn(among.Today)).ToListAsync(cancellationToken);
        Dictionary<long, int> subgoals = await db.CountSubgoalsAsync(ids, among.Readable, cancellationToken);
        Dictionary<long, int> listed = await db.CountSubgoalsAsync(ids, among.Passing, cancellationToken);
        GoalTree tree = await trees.ReadAsync(ids, cancellationToken);
        return goals.Select(goal => GoalListRow.From(goal, new GoalListReadout(tree.StandingOf(goal.Id), subgoals.GetValueOrDefault(goal.Id), listed.GetValueOrDefault(goal.Id)))).ToList();
    }

    /// <summary>The goals a list counts sub-goals among: those the caller may read and those of them that pass its filters, as they stand on <paramref name="Today" />.</summary>
    private sealed record ListedAmong(IQueryable<Goal> Readable, IQueryable<Goal> Passing, DateOnly Today);

    /// <summary>What <paramref name="Query" /> narrows goals to on <paramref name="Today" />.</summary>
    private sealed record Narrowing(GoalsQuery Query, DateOnly Today)
    {
        /// <summary>Those of <paramref name="goals" /> that the period, status, owner and closed goals the query asks for leave.</summary>
        public IQueryable<Goal> Of(IQueryable<Goal> goals)
        {
            if (!Query.IsClosedShown)
                goals = goals.Where(goal => goal.ClosingUpdateId == null);

            if (Query.PeriodStartsOn is { } startsOn)
                goals = goals.Where(goal => goal.Period.StartsOn == startsOn);

            if (Query.PeriodEndsOn is { } endsOn)
                goals = goals.Where(goal => goal.Period.EndsOn == endsOn);

            if (Query.OwnerId is { } ownerId)
                goals = goals.Where(goal => goal.OwnerId == ownerId);

            if (Query.Status is not { } filter)
                return goals;

            if (filter == GoalStatusFilter.Overdue)
                return goals.Where(goal => goal.ClosingUpdateId == null && goal.Period.EndsOn < Today);

            GoalStatus? wanted = filter.ToStatus();
            Expression<Func<GoalStatus?, bool>> isWanted = status => status == wanted;
            return goals.Where(isWanted.Of(GoalSummary.STATUS));
        }
    }
}
