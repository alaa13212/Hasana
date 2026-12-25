using Hasana.Domain.Calendar;
using Hasana.Domain.Goals;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Goals;

/// <summary>Reminds whoever answers for an open goal as the last Working day of its Status cadence's period or of its Goal period starts, once for each day.</summary>
internal sealed class GoalReminderWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<GoalReminderWorker> logger) : CalendarWorkerBase(scopes, clock, logger)
{
    /// <summary>How many goals are read at a time.</summary>
    private const int GOALS_AT_ONCE = 500;

    protected override async Task CheckAsync(IServiceProvider services, WorkingCalendar calendar, CancellationToken cancellationToken)
    {
        HasanaDbContext db = services.GetRequiredService<HasanaDbContext>();
        INoticeProducer notices = services.GetRequiredService<INoticeProducer>();
        DateOnly today = calendar.Today;
        int goalYearStartMonth = await db.ReadGoalYearStartMonthAsync(cancellationToken);
        IQueryable<Goal> unreminded = db.Goals.Where(goal => goal.ClosingUpdateId == null && goal.RemindedOn != today);
        await ForEachPageAsync(async after => await unreminded.AsNoTracking().Where(goal => goal.Id > after).OrderBy(goal => goal.Id).Take(GOALS_AT_ONCE).Select(GoalReminders.FROM_GOAL).ToListAsync(cancellationToken), async page =>
        {
            foreach (GoalReminders found in page.Where(reminders => reminders.DueToday(calendar, goalYearStartMonth) is not null))
            {
                await db.ChangeHoldingGoalAsync(found.GoalId, async () =>
                {
                    IQueryable<Goal> held = unreminded.Where(goal => goal.Id == found.GoalId);
                    if (await held.AsNoTracking().Select(GoalReminders.FROM_GOAL).SingleOrDefaultAsync(cancellationToken) is not { } reminders
                        || reminders.DueToday(calendar, goalYearStartMonth) is not { } kind)
                        return;

                    Goal goal = await held.SingleAsync(cancellationToken);
                    goal.RemindedOn = today;
                    await notices.ProduceGoalReminderAsync(goal, kind, cancellationToken);
                    await db.SaveChangesAsync(cancellationToken);
                });
            }

            return page.Count == GOALS_AT_ONCE ? page[^1].GoalId : null;
        });
    }
}
