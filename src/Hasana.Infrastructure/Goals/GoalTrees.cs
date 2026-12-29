using Hasana.Domain.Extensions;
using Hasana.Domain.Goals;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Goals;

internal sealed class GoalTrees(HasanaDbContext db) : IGoalTrees
{
    private static readonly string[] SUBGOAL_KINDS = GoalMeasureKindExtensions.FROM_SUBGOALS.Select(kind => kind.ToString()).ToArray();

    public async Task<GoalTree> ReadAsync(IReadOnlyCollection<long> goalIds, CancellationToken cancellationToken)
    {
        IQueryable<long> counted = SelfAndCounted(goalIds.ToArray());
        List<GoalNode> goals = await db.Goals.AsNoTracking().Where(goal => counted.Contains(goal.Id)).Select(goal => new GoalNode
        {
            Id = goal.Id,
            Measure = goal.Measure,
            Line = goal.Line,
            IsClosed = goal.ClosingUpdateId != null,
            Result = goal.ClosingUpdate == null ? null : goal.ClosingUpdate.Value,
            ClosedAt = goal.ClosingUpdate == null ? null : goal.ClosingUpdate.Progress,
            LatestValue = db.GoalValues.Where(value => value.GoalId == goal.Id && value.Line == goal.Line)
                .OrderByDescending(value => value.At).ThenByDescending(value => value.Id).Select(value => (decimal?)value.Number).FirstOrDefault(),
        }).ToListAsync(cancellationToken);
        if (!goals.Any(goal => goal.Measure.Kind.IsAutomatic()))
            return new GoalTree(goals, [], new Dictionary<long, ProjectMilestoneStanding>());

        List<GoalConnection> connections = await db.GoalConnections.AsNoTracking()
            .Where(connection => counted.Contains(connection.GoalId) && GoalMeasureKindExtensions.AUTOMATIC.Contains(connection.Goal.Measure.Kind)).ToListAsync(cancellationToken);
        return new GoalTree(goals, connections, goals.Any(goal => goal.Measure.Kind == GoalMeasureKind.Milestones) ? await ReadProjectsAsync(counted, cancellationToken) : new Dictionary<long, ProjectMilestoneStanding>());
    }

    /// <summary>The Delivery projects connected to those of the goals with <paramref name="goalIds" /> that are measured by Milestones, by id.</summary>
    private async Task<Dictionary<long, ProjectMilestoneStanding>> ReadProjectsAsync(IQueryable<long> goalIds, CancellationToken cancellationToken)
    {
        IQueryable<TaskItem> milestones = db.Tasks.WhereStandingMilestone();
        IQueryable<TaskItem> reached = milestones.WhereReached();
        IQueryable<StatusUpdate> givingStatus = db.StatusUpdates.GivingStatus();
        IQueryable<long?> connectedIds = db.GoalConnections.Where(connection => goalIds.Contains(connection.GoalId) && connection.Goal.Measure.Kind == GoalMeasureKind.Milestones)
            .Select(connection => connection.ProjectId);
        return await db.Projects.AsNoTracking().Where(project => project.Kind == ProjectKind.Delivery && connectedIds.Contains(project.Id)).Select(project => new
        {
            project.Id,
            Standing = new ProjectMilestoneStanding(milestones.Count(task => task.ProjectId == project.Id), reached.Count(task => task.ProjectId == project.Id),
                givingStatus.Where(update => update.ProjectId == project.Id).Select(update => (StatusUpdateValue?)update.Value).FirstOrDefault()),
        }).ToDictionaryAsync(project => project.Id, project => project.Standing, cancellationToken);
    }

    /// <summary>The ids of <paramref name="goalIds" /> and of every goal under them whose progress theirs is worked out from, each once.</summary>
    private IQueryable<long> SelfAndCounted(long[] goalIds) =>
        db.Database.SqlQuery<long>($"""
            WITH RECURSIVE counted(id) AS (
                SELECT unnest({goalIds})
                UNION
                SELECT connection.subgoal_id FROM counted
                JOIN goals goal ON goal.id = counted.id AND goal.deleted_at IS NULL AND goal.closing_update_id IS NULL AND goal.measure_kind = ANY({SUBGOAL_KINDS})
                JOIN goal_connections connection ON connection.goal_id = goal.id AND connection.subgoal_id IS NOT NULL)
            SELECT id AS "Value" FROM counted
            """);
}
