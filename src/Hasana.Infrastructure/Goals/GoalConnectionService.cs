using Hasana.Application.Calendar;
using Hasana.Application.Goals;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Goals;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Projects;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Goals;

internal sealed class GoalConnectionService(HasanaDbContext db, IGoalAccess access, IGoalTrees trees, IGoalActivityLog activity, IVisibility visibility, IWorkingCalendarService calendars, TimeProvider clock) : IGoalConnectionService
{
    public async Task<GoalConnections> GetConnectionsAsync(long goalId, CancellationToken cancellationToken)
    {
        await access.RequireReadAsync(goalId, cancellationToken);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        DateOnly today = (await calendars.ReadCalendarAsync(clock, cancellationToken)).Today;
        IQueryable<GoalConnection> connected = db.GoalConnections.Where(connection => connection.GoalId == goalId);
        List<GoalConnection> connections = await connected.AsNoTracking().OrderBy(connection => connection.Id).ToListAsync(cancellationToken);
        IQueryable<Goal> readable = db.Goals.Where(scope.Goals);
        IQueryable<Goal> under = readable.Where(goal => connected.Any(connection => connection.SubgoalId == goal.Id));
        List<GoalSummary> goals = await under.Select(GoalSummary.ReadOn(today)).ToListAsync(cancellationToken);
        List<Project> projects = await db.Projects.AsNoTracking().Include(project => project.Team).Where(scope.Projects)
            .Where(project => connected.Any(connection => connection.ProjectId == project.Id)).ToListAsync(cancellationToken);
        List<Portfolio> portfolios = await db.Portfolios.AsNoTracking().Include(portfolio => portfolio.Team).Where(scope.Portfolios)
            .Where(portfolio => connected.Any(connection => connection.PortfolioId == portfolio.Id)).ToListAsync(cancellationToken);
        GoalTree tree = await trees.ReadAsync([goalId, .. goals.Select(goal => goal.Id)], cancellationToken);
        if (!tree.Holds(goalId))
            throw new RefusedException(Refusal.UnknownGoal);

        Dictionary<long, int> subgoalCounts = await db.CountSubgoalsAsync(under, readable, cancellationToken);
        List<ConnectedGoalRow> subgoals = connections.Join(goals, connection => connection.SubgoalId, goal => goal.Id, (connection, goal) =>
            ConnectedGoalRow.From(connection, new ConnectedGoalReadout(goal, tree.StandingOf(goal.Id), tree.ContributionOf(connection).Counting, subgoalCounts.GetValueOrDefault(goal.Id)))).ToList();
        List<ConnectedWorkRow> work = connections
            .SelectMany(connection => projects.Where(project => project.Id == connection.ProjectId).Select(project => ConnectedWorkRow.From(connection, new ConnectedProjectReadout(project, tree.ContributionOf(connection).Counting, tree.MilestonesOf(connection))))
                .Concat(portfolios.Where(portfolio => portfolio.Id == connection.PortfolioId).Select(portfolio => ConnectedWorkRow.From(connection, portfolio))))
            .ToList();
        List<GoalSummary> parents = await db.Goals.Where(scope.Goals).Where(goal => db.GoalConnections.Any(connection => connection.GoalId == goal.Id && connection.SubgoalId == goalId))
            .OrderBy(goal => goal.Name).ThenBy(goal => goal.Id).Select(GoalSummary.ReadOn(today)).ToListAsync(cancellationToken);
        return new GoalConnections(subgoals, work, parents, HasHiddenGoals: connections.Count(IsSubgoal) > subgoals.Count, HasHiddenWork: connections.Count(connection => !IsSubgoal(connection)) > work.Count);
    }

    public async Task<IReadOnlyList<GoalItemChoice>> GetChoicesAsync(long goalId, GoalChoiceKind kind, CancellationToken cancellationToken)
    {
        Goal goal = await access.RequireReadAsync(goalId, cancellationToken);
        if (!await access.CanChangeAsync(goal.TeamId, cancellationToken))
            throw new RefusedException(Refusal.GoalChangeNotAllowed);

        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<GoalConnection> connected = db.GoalConnections.Where(connection => connection.GoalId == goalId);
        IQueryable<long> above = SelfAndAbove(goalId, []);
        IQueryable<Project> projects = db.Projects.Where(scope.Projects).Where(Project.IsActive).Where(project => !connected.Any(connection => connection.ProjectId == project.Id));
        IQueryable<GoalItemChoice> choices = kind switch
        {
            GoalChoiceKind.Goal => db.Goals.Where(scope.Goals).Where(candidate => !above.Contains(candidate.Id) && !connected.Any(connection => connection.SubgoalId == candidate.Id))
                .OrderBy(candidate => candidate.Team == null ? 0 : 1).ThenBy(candidate => candidate.Team!.Name).ThenBy(candidate => candidate.Name).ThenBy(candidate => candidate.Id).Select(GoalItemChoice.FROM_GOAL),
            GoalChoiceKind.Project => ChoicesOf(projects),
            GoalChoiceKind.DeliveryProject => ChoicesOf(projects.Where(project => project.Kind == ProjectKind.Delivery)),
            GoalChoiceKind.Backlog => ChoicesOf(projects.Where(project => project.Kind == ProjectKind.Backlog)),
            GoalChoiceKind.Portfolio => db.Portfolios.Where(scope.Portfolios).Where(portfolio => !connected.Any(connection => connection.PortfolioId == portfolio.Id))
                .OrderBy(portfolio => portfolio.Team.Name).ThenBy(portfolio => portfolio.Name).ThenBy(portfolio => portfolio.Id).Select(GoalItemChoice.FROM_PORTFOLIO),
            _ => throw new RefusedException(Refusal.UnknownGoalItemKind),
        };
        return await choices.ToListAsync(cancellationToken);
    }

    public Task ConnectAsync(GoalItemForm form, CancellationToken cancellationToken) =>
        ChangeItemAsync(form, async (goal, connection) =>
        {
            if (connection is not null)
                return;

            if (form.Item.SubgoalId is { } subgoalId)
            {
                await db.HoldGoalNestingAsync(cancellationToken);
                await RequireNoCircleAsync(goal.Id, subgoalId, cancellationToken);
            }

            GoalConnection added = GoalConnection.Of(goal.Id, form.Item);
            db.GoalConnections.Add(added);
            activity.Record(GoalActivity.About(added, GoalActivityKind.ItemConnected));
        }, cancellationToken);

    public Task DisconnectAsync(GoalItemForm form, CancellationToken cancellationToken) =>
        ChangeItemAsync(form, (_, connection) =>
        {
            if (connection is null)
                return Task.CompletedTask;

            db.GoalConnections.Remove(connection);
            activity.Record(GoalActivity.About(connection, GoalActivityKind.ItemDisconnected));
            return Task.CompletedTask;
        }, cancellationToken);

    public Task SetWeightAsync(GoalItemWeightForm form, CancellationToken cancellationToken) =>
        ChangeItemAsync(form, (_, connection) =>
        {
            if (connection is null)
                throw new RefusedException(Refusal.GoalItemNotConnected);

            if (connection.Weight == form.Weight)
                return Task.CompletedTask;

            GoalActivity reweighted = GoalActivity.About(connection, GoalActivityKind.ItemReweighted);
            (reweighted.FromWeight, reweighted.ToWeight) = (connection.Weight, form.Weight);
            activity.Record(reweighted);
            connection.Weight = form.Weight;
            return Task.CompletedTask;
        }, cancellationToken);

    /// <summary>The choices of <paramref name="projects" />, by team, then by name.</summary>
    private static IQueryable<GoalItemChoice> ChoicesOf(IQueryable<Project> projects) =>
        projects.OrderBy(project => project.Team.Name).ThenBy(project => project.Name).ThenBy(project => project.Id).Select(GoalItemChoice.FROM_PROJECT);

    private static bool IsSubgoal(GoalConnection connection) => connection.SubgoalId is not null;

    /// <summary>
    ///     Runs <paramref name="change" /> on the goal <paramref name="form" /> names and its connection to the item, null for none, while holding the goal; refuses
    ///     unless the caller may change the goal and read the item.
    /// </summary>
    private async Task ChangeItemAsync(GoalItemForm form, Func<Goal, GoalConnection?, Task> change, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await access.ChangeOpenAsync(form.GoalId, async goal =>
        {
            await RequireReadableAsync(form.Item, cancellationToken);
            await change(goal, await db.GoalConnections.SingleOrDefaultAsync(GoalConnection.Connects(goal.Id, form.Item), cancellationToken));
        }, cancellationToken);
    }

    /// <summary>Refuses unless the caller may read <paramref name="item" />.</summary>
    private async Task RequireReadableAsync(GoalItem item, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        (bool isReadable, Refusal refusal) = item.Kind switch
        {
            GoalItemKind.Project => (await db.Projects.Where(scope.Projects).AnyAsync(project => project.Id == item.Id, cancellationToken), Refusal.UnknownProject),
            GoalItemKind.Portfolio => (await db.Portfolios.Where(scope.Portfolios).AnyAsync(portfolio => portfolio.Id == item.Id, cancellationToken), Refusal.UnknownPortfolio),
            _ => (await db.Goals.Where(scope.Goals).AnyAsync(goal => goal.Id == item.Id, cancellationToken), Refusal.UnknownGoal),
        };
        if (!isReadable)
            throw new RefusedException(refusal);
    }

    /// <summary>
    ///     Refuses when the goal with <paramref name="subgoalId" /> is the one with <paramref name="goalId" /> or one it sits under at any depth, naming the circle only when
    ///     the caller may read every goal on one.
    /// </summary>
    private async Task RequireNoCircleAsync(long goalId, long subgoalId, CancellationToken cancellationToken)
    {
        IQueryable<long> above = SelfAndAbove(goalId, []);
        if (!await above.ContainsAsync(subgoalId, cancellationToken))
            return;

        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<Goal> readable = db.Goals.Where(scope.Goals);
        long[] hiddenIds = await above.Where(id => !readable.Any(goal => goal.Id == id)).ToArrayAsync(cancellationToken);
        bool isCircleReadable = await SelfAndAbove(goalId, hiddenIds).ContainsAsync(subgoalId, cancellationToken);
        throw new RefusedException(isCircleReadable ? Refusal.GoalCycle : Refusal.GoalNotConnectable);
    }

    /// <summary>The ids of the goal with <paramref name="goalId" /> and of every goal, not deleted, it sits under at any depth without passing one of <paramref name="hiddenIds" />, each once.</summary>
    private IQueryable<long> SelfAndAbove(long goalId, long[] hiddenIds) =>
        db.Database.SqlQuery<long>($"""
            WITH RECURSIVE above(id) AS (
                SELECT {goalId}
                UNION
                SELECT connection.goal_id FROM goal_connections connection JOIN above ON connection.subgoal_id = above.id
                JOIN goals goal ON goal.id = connection.goal_id AND goal.deleted_at IS NULL
                WHERE connection.goal_id <> ALL({hiddenIds}))
            SELECT id AS "Value" FROM above
            """);
}
