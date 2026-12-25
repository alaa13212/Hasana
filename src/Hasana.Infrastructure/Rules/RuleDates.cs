using Hasana.Application.Rules;
using Hasana.Domain.Extensions;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Rules;

internal sealed class RuleDates(HasanaDbContext db, IWorkChanges changes, IRuleQueue queue, IChangeActor actor) : IRuleDates
{
    private IQueryable<Rule> Waiting => db.Rules.Running().Where(rule => rule.TriggerKind == RuleTriggerKind.DateComing);

    public async Task<IReadOnlyList<RuleTiming>> ReadTimingsAsync(CancellationToken cancellationToken) =>
        (await Waiting.Select(rule => new { rule.TriggerDate, rule.TriggerDayOffset, rule.TriggerDayUnit }).Distinct().ToListAsync(cancellationToken))
        .Select(timing => new RuleTiming(timing.TriggerDate!.Value, new RuleDay(timing.TriggerDayOffset!.Value, timing.TriggerDayUnit!.Value)))
        .ToList();

    public IQueryable<long> TasksWaiting(RuleTiming timing, DaysToStart days)
    {
        IQueryable<RuleListing> listings = db.RuleListings();
        ((RuleDate date, (int offset, RuleDayUnit unit)), (DateOnly first, DateOnly last)) = (timing, timing.Day.DatesReaching(days.Days, days.Calendar));
        return from task in db.Tasks.AsNoTracking()
               let counted = date == RuleDate.Due ? task.DueDate : date == RuleDate.Start ? task.StartDate : task.RequestedDate
               where task.ClosedAt == null && counted >= first && counted <= last
                                           && (date != RuleDate.Due || !db.OpenDueDatePauses.Any(pause => pause.TaskId == task.Id))
                                           && Waiting.Any(rule => rule.TriggerDate == date && rule.TriggerDayOffset == offset && rule.TriggerDayUnit == unit
                                                                  && listings.Any(listing => listing.TaskId == task.Id && listing.ProjectId == rule.ProjectId
                                                                                                                       && listing.CanRunOnSubtasks == rule.CanRunOnSubtasks)
                                                                  && !db.RuleDateRuns.Any(run => run.RuleId == rule.Id && run.TaskId == task.Id && run.Date == date && run.On == counted
                                                                                                 && run.Offset == offset && run.Unit == unit)
                                                                  && !db.RuleDateCauses.Any(cause => cause.RuleId == rule.Id && cause.TaskId == task.Id && cause.Date == date && cause.On == counted))
               select task.Id;
    }

    public Task StartAsync(long taskId, DaysToStart days, CancellationToken cancellationToken) => changes.ChangeTasksAsync([taskId], async () =>
    {
        if (await db.Tasks.AsNoTracking().SingleOrDefaultAsync(task => task.Id == taskId && task.ClosedAt == null, cancellationToken) is not { } open)
            return;

        List<Rule> rules = await Waiting.AsNoTracking().Where(db.IsForTask(taskId)).ToListAsync(cancellationToken);
        List<RuleDateRun> done = await db.RuleDateRuns.AsNoTracking().Where(run => run.TaskId == taskId).ToListAsync(cancellationToken);
        List<RuleDateCause> causes = await db.RuleDateCauses.AsNoTracking().Where(cause => cause.TaskId == taskId).ToListAsync(cancellationToken);
        bool isPaused = await db.OpenDueDatePauses.AnyAsync(pause => pause.TaskId == taskId, cancellationToken);
        List<ComingDay> coming = rules.Select(rule => days.ComingFor(rule, open)).OfType<ComingDay>()
            .Where(day => !(isPaused && day.Run.Date == RuleDate.Due) && !done.Exists(day.Run.IsSameAs)
                                                                              && !causes.Exists(cause => (cause.RuleId, cause.Date, cause.On) == (day.Rule.Id, day.Run.Date, day.Run.On))).ToList();
        if (coming.Exists(day => day.Day < days.Calendar.Today))
        {
            RuleDayStanding standing = await RuleDayStanding.ReadAsync(db, open, cancellationToken);
            coming.RemoveAll(day => day.Day < days.Calendar.Today && days.Calendar.DayOf(standing.SinceFor(day.Rule)) > day.Day);
        }

        db.RuleDateRuns.AddRange(coming.Select(day => day.Run));
        await queue.AddAsync(coming.Select(day => new RuleStart(taskId, day.Rule) { DateRun = day.Run }).ToList(), RuleCause.DAY, cancellationToken);
    }, cancellationToken);

    public async Task NoteCausesAsync(IReadOnlyCollection<TaskItem> tasks, IReadOnlyCollection<RuleDate> dates, CancellationToken cancellationToken)
    {
        if (actor.Rule is not { } mark)
            return;

        long[] led = mark.Cause.Through(mark.RuleId).Led;
        long[] taskIds = tasks.Select(task => task.Id).ToArray();
        List<long> ruleIds = await db.Rules.Standing().Where(rule => led.Contains(rule.Id)).Select(rule => rule.Id).ToListAsync(cancellationToken);
        HashSet<(long RuleId, long TaskId, RuleDate Date, DateOnly On)> noted = (await db.RuleDateCauses.AsNoTracking().Where(cause => taskIds.Contains(cause.TaskId)).ToListAsync(cancellationToken))
            .Select(cause => (cause.RuleId, cause.TaskId, cause.Date, cause.On)).ToHashSet();
        db.RuleDateCauses.AddRange(
            from task in tasks
            from date in dates
            let day = date.Of(task)
            where day is not null
            from ruleId in ruleIds
            where !noted.Contains((ruleId, task.Id, date, day.Value))
            select new RuleDateCause { RuleId = ruleId, TaskId = task.Id, Date = date, On = day.Value });
    }

    public Task ChangeNotingCausesAsync(long taskId, Func<Task> change, CancellationToken cancellationToken) => changes.ChangeTogetherAsync(async () =>
    {
        TaskItem? before = await ReadAsync();
        await change();
        await changes.ChangeTasksAsync([taskId], async () =>
        {
            if (before is not null && await ReadAsync() is { } after)
                await NoteCausesAsync([after], Enum.GetValues<RuleDate>().Where(date => date.Of(after) != date.Of(before)).ToList(), cancellationToken);
        }, cancellationToken);

        Task<TaskItem?> ReadAsync() => db.Tasks.AsNoTracking().SingleOrDefaultAsync(task => task.Id == taskId, cancellationToken);
    }, cancellationToken);
}
