using System.Linq.Expressions;
using Hasana.Application.Extensions;
using Hasana.Application.Goals;
using Hasana.Application.SignIn;
using Hasana.Application.Visibility;
using Hasana.Domain.Extensions;
using Hasana.Domain.Goals;
using Hasana.Domain.People;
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
        IQueryable<Goal> all = await ReadListableAsync(readable, query, cancellationToken);
        Narrowing narrowing = new(query, today);
        ListedAmong among = new(readable, narrowing.Of(readable), today);
        IQueryable<Goal> matches = narrowing.Of(all);
        IReadOnlyList<GoalListRow> top = await ReadRowsAsync(
            matches.Where(goal => !db.GoalConnections.Any(connection => connection.SubgoalId == goal.Id && matches.Any(parent => parent.Id == connection.GoalId))), among, cancellationToken);
        long[] askedIds = query.OpenedIds.Distinct().Take(GoalsQuery.MAX_OPENED).ToArray();
        IReadOnlyList<GoalConnection> connections = await ReadConnectionsAsync(askedIds, among.Passing, cancellationToken);
        long[] openedIds = WithAllUnder(askedIds.Intersect(top.Select(row => row.Goal.Id)), connections.Where(connection => askedIds.Contains(connection.SubgoalId!.Value)));
        IReadOnlyList<GoalListRow> subgoals = openedIds.Length == 0 ? [] : await ReadRowsAsync(
            among.Passing.Where(goal => db.GoalConnections.Any(connection => connection.SubgoalId == goal.Id && openedIds.Contains(connection.GoalId))), among, cancellationToken);
        long? ownerId = query.OwnerId;
        List<Person> owners = await db.People.AsNoTracking().Where(person => person.Id == ownerId || all.Any(goal => goal.OwnerId == person.Id)).ToListAsync(cancellationToken);
        return GoalList.From(new GoalListReadout(top, openedIds, connections, subgoals, await ReadPeriodsAsync(all, cancellationToken), owners));
    }

    /// <summary><paramref name="goalIds" /> and the ids of the goals under them at any depth by <paramref name="connections" />, each once.</summary>
    private static long[] WithAllUnder(IEnumerable<long> goalIds, IEnumerable<GoalConnection> connections)
    {
        ILookup<long, long> subgoalIds = connections.ToLookup(connection => connection.GoalId, connection => connection.SubgoalId!.Value);
        HashSet<long> reached = new();
        Queue<long> waiting = new(goalIds);
        while (waiting.TryDequeue(out long goalId))
        {
            if (!reached.Add(goalId))
                continue;

            foreach (long subgoalId in subgoalIds[goalId])
                waiting.Enqueue(subgoalId);
        }

        return reached.ToArray();
    }

    /// <summary>The Goal periods of <paramref name="goals" />, each once, the first to start leading and the longest of those that start together last.</summary>
    private static async Task<IReadOnlyList<GoalPeriod>> ReadPeriodsAsync(IQueryable<Goal> goals, CancellationToken cancellationToken) =>
        (await goals.Select(goal => new { goal.Period.Kind, goal.Period.Number, goal.Period.StartsOn, goal.Period.EndsOn }).Distinct()
            .OrderBy(period => period.StartsOn).ThenBy(period => period.EndsOn).ThenByDescending(period => period.Number).ToListAsync(cancellationToken))
        .Select(period => new GoalPeriod(period.Kind, period.Number, period.StartsOn, period.EndsOn)).ToList();

    /// <summary>What connects the goals with <paramref name="goalIds" /> to those of <paramref name="passing" /> right under them.</summary>
    private async Task<IReadOnlyList<GoalConnection>> ReadConnectionsAsync(long[] goalIds, IQueryable<Goal> passing, CancellationToken cancellationToken) =>
        goalIds.Length == 0 ? [] : await db.GoalConnections.AsNoTracking()
            .Where(connection => goalIds.Contains(connection.GoalId) && passing.Any(goal => goal.Id == connection.SubgoalId)).ToListAsync(cancellationToken);

    /// <summary>Those of <paramref name="readable" /> that the list <paramref name="query" /> asks for can show, at its top or under other goals of it.</summary>
    private async Task<IQueryable<Goal>> ReadListableAsync(IQueryable<Goal> readable, GoalsQuery query, CancellationToken cancellationToken)
    {
        long callerId = session.RequirePersonId();
        if (query.Scope == GoalScope.Mine)
            return readable.Where(goal => goal.OwnerId == callerId);

        long? teamId = query.Scope == GoalScope.Team ? query.TeamId : null;
        IQueryable<long> under = GoalsOfAndUnder(teamId, []);
        long[] hiddenIds = await db.Goals.Where(goal => under.Contains(goal.Id) && !readable.Any(seen => seen.Id == goal.Id)).Select(goal => goal.Id).ToArrayAsync(cancellationToken);
        IQueryable<long> listable = GoalsOfAndUnder(teamId, hiddenIds);
        return readable.Where(goal => listable.Contains(goal.Id));
    }

    /// <summary>
    ///     The ids of the goals, not deleted, of the team with <paramref name="teamId" />, or of the Organisation for null, and of every goal under them at any depth, each once and
    ///     none by way of one of <paramref name="hiddenIds" />.
    /// </summary>
    private IQueryable<long> GoalsOfAndUnder(long? teamId, long[] hiddenIds) =>
        db.Database.SqlQuery<long>($"""
            WITH RECURSIVE listable(id) AS (
                SELECT goal.id FROM goals goal WHERE goal.team_id IS NOT DISTINCT FROM {teamId} AND goal.deleted_at IS NULL AND goal.id <> ALL({hiddenIds})
                UNION
                SELECT goal.id FROM listable
                JOIN goal_connections connection ON connection.goal_id = listable.id
                JOIN goals goal ON goal.id = connection.subgoal_id AND goal.deleted_at IS NULL AND goal.id <> ALL({hiddenIds}))
            SELECT id AS "Value" FROM listable
            """);

    /// <summary>The rows of <paramref name="goals" />, in the order a list shows them, with how many of <paramref name="among" /> sit under each.</summary>
    private async Task<IReadOnlyList<GoalListRow>> ReadRowsAsync(IQueryable<Goal> goals, ListedAmong among, CancellationToken cancellationToken)
    {
        List<GoalSummary> summaries = await goals.InListOrder().Select(GoalSummary.ReadOn(among.Today)).ToListAsync(cancellationToken);
        if (summaries.Count == 0)
            return [];

        Dictionary<long, int> subgoals = await db.CountSubgoalsAsync(goals, among.Readable, cancellationToken);
        Dictionary<long, int> listed = await db.CountSubgoalsAsync(goals, among.Passing, cancellationToken);
        GoalTree tree = await trees.ReadAsync(summaries.Select(goal => goal.Id).ToList(), cancellationToken);
        return summaries.Select(goal => GoalListRow.From(goal, new GoalListRowReadout(tree.StandingOf(goal.Id), subgoals.GetValueOrDefault(goal.Id), listed.GetValueOrDefault(goal.Id)))).ToList();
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
                return goals.Where(GoalSummary.OverdueOn(Today));

            GoalStatus? wanted = filter.ToStatus();
            Expression<Func<GoalStatus?, bool>> isWanted = status => status == wanted;
            return goals.Where(isWanted.Of(GoalSummary.STATUS));
        }
    }
}
