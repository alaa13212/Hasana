using Hasana.Application.LiveUpdates;
using Hasana.Domain.Calendar;
using Hasana.Domain.Extensions;
using Hasana.Domain.Goals;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Jobs;
using Hasana.Infrastructure.LiveUpdates;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Goals;

/// <summary>Keeps one value a day on the progress line of each open automatic goal.</summary>
internal sealed class DailyGoalValueWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<DailyGoalValueWorker> logger) : CalendarWorkerBase(scopes, clock, logger)
{
    /// <summary>How many goals are worked out at a time.</summary>
    private const int GOALS_AT_ONCE = 200;

    protected override async Task CheckAsync(IServiceProvider services, WorkingCalendar calendar, CancellationToken cancellationToken)
    {
        HasanaDbContext db = services.GetRequiredService<HasanaDbContext>();
        IGoalTrees trees = services.GetRequiredService<IGoalTrees>();
        ILiveReach reach = services.GetRequiredService<ILiveReach>();
        DateOnly today = calendar.Today;
        IQueryable<Goal> due = db.Goals.AsNoTracking().Where(goal => goal.ClosingUpdateId == null && GoalMeasureKindExtensions.AUTOMATIC.Contains(goal.Measure.Kind)
                                                                     && !db.GoalValues.Any(value => value.GoalId == goal.Id && value.Line == goal.Line && value.Day == today));
        await ForEachPageAsync(async after => await due.Where(goal => goal.Id > after).OrderBy(goal => goal.Id).Take(GOALS_AT_ONCE).Select(goal => new DueLine(goal.Id, goal.Line)).ToListAsync(cancellationToken), async page =>
        {
            GoalTree tree = await trees.ReadAsync(page.Select(line => line.GoalId).ToArray(), cancellationToken);
            foreach (DueLine line in page)
            {
                if (tree.StandingOf(line.GoalId) is { } standing && await KeepAsync(db, new DailyValue(line, today, standing), cancellationToken))
                    reach.Record(db, [new LiveItem(LiveItemKind.Goal, line.GoalId)]);
            }

            return page.Count == GOALS_AT_ONCE ? page[^1].GoalId : null;
        });
    }

    /// <summary>Keeps <paramref name="value" /> and answers whether it did: not when another server kept one of the day, nor once the goal is closed, deleted or measured another way.</summary>
    private async Task<bool> KeepAsync(HasanaDbContext db, DailyValue value, CancellationToken cancellationToken) =>
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO goal_values (goal_id, line, kind, unit, number, at, day)
            SELECT goal.id, goal.line, goal.measure_kind, goal.measure_unit, {value.Standing.Current}, {Clock.GetUtcNow()}, {value.Day} FROM goals goal
            WHERE goal.id = {value.Line.GoalId} AND goal.line = {value.Line.Line} AND goal.closing_update_id IS NULL AND goal.deleted_at IS NULL
            ON CONFLICT (goal_id, line, day) DO NOTHING
            """, cancellationToken) > 0;

    /// <summary>How far a goal is on a day.</summary>
    private sealed record DailyValue(DueLine Line, DateOnly Day, GoalStanding Standing);

    /// <summary>The progress line of a goal that has no value of the day yet.</summary>
    private sealed record DueLine(long GoalId, int Line);
}
