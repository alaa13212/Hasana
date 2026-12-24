using Hasana.Application.Rules;
using Hasana.Domain.Rules;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Rules;

internal sealed class RuleDates(HasanaDbContext db, IWorkChanges changes, IRuleQueue queue) : IRuleDates
{
    private IQueryable<Rule> Waiting => db.Rules.Running().Where(rule => rule.TriggerKind == RuleTriggerKind.DateComing);

    public async Task<IReadOnlyList<RuleTiming>> ReadTimingsAsync(CancellationToken cancellationToken) =>
        (await Waiting.Select(rule => new { rule.TriggerDate, rule.TriggerDayOffset, rule.TriggerDayUnit }).Distinct().ToListAsync(cancellationToken))
        .Select(timing => new RuleTiming(timing.TriggerDate!.Value, new RuleDay(timing.TriggerDayOffset!.Value, timing.TriggerDayUnit!.Value)))
        .ToList();

    public IQueryable<long> TasksWaiting(RuleTiming timing, DaysToStart days)
    {
        IQueryable<TaskListing> listings = db.TaskListings();
        ((RuleDate date, (int offset, RuleDayUnit unit)), (DateOnly first, DateOnly last)) = (timing, timing.Day.DatesReaching(days.Days, days.Calendar));
        return from task in db.Tasks.AsNoTracking()
               let counted = date == RuleDate.Due ? task.DueDate : date == RuleDate.Start ? task.StartDate : task.RequestedDate
               where task.ClosedAt == null && counted >= first && counted <= last
                                           && (date != RuleDate.Due || !db.OpenDueDatePauses.Any(pause => pause.TaskId == task.Id))
                                           && Waiting.Any(rule => rule.TriggerDate == date && rule.TriggerDayOffset == offset && rule.TriggerDayUnit == unit
                                                                  && (db.TaskHomes.Any(home => home.TaskId == task.Id && home.ProjectId == rule.ProjectId)
                                                                      || rule.CanRunOnSubtasks && listings.Any(listing => listing.TaskId == task.Id && listing.ProjectId == rule.ProjectId))
                                                                  && !db.RuleDateRuns.Any(run => run.RuleId == rule.Id && run.TaskId == task.Id && run.Date == date && run.On == counted
                                                                                                 && run.Offset == offset && run.Unit == unit))
               select task.Id;
    }

    public Task StartAsync(long taskId, DaysToStart days, CancellationToken cancellationToken) => changes.ChangeTasksAsync([taskId], async () =>
    {
        if (await db.Tasks.AsNoTracking().SingleOrDefaultAsync(task => task.Id == taskId && task.ClosedAt == null, cancellationToken) is not { } open)
            return;

        List<Rule> rules = await Waiting.AsNoTracking().Where(db.IsForTask(taskId)).ToListAsync(cancellationToken);
        List<RuleDateRun> done = await db.RuleDateRuns.AsNoTracking().Where(run => run.TaskId == taskId).ToListAsync(cancellationToken);
        bool isPaused = await db.OpenDueDatePauses.AnyAsync(pause => pause.TaskId == taskId, cancellationToken);
        List<ComingDay> coming = rules.Select(rule => days.ComingFor(rule, open)).OfType<ComingDay>()
            .Where(day => !(isPaused && day.Run.Date == RuleDate.Due) && !done.Exists(day.Run.IsSameAs)).ToList();
        if (coming.Exists(day => day.Day < days.Calendar.Today))
        {
            RuleDayStanding standing = await RuleDayStanding.ReadAsync(db, open, cancellationToken);
            coming.RemoveAll(day => day.Day < days.Calendar.Today && days.Calendar.DayOf(standing.SinceFor(day.Rule)) > day.Day);
        }

        db.RuleDateRuns.AddRange(coming.Select(day => day.Run));
        await queue.AddAsync(coming.Select(day => new RuleStart(taskId, day.Rule) { DateRun = day.Run }).ToList(), RuleCause.DAY, cancellationToken);
    }, cancellationToken);
}
