using Hasana.Application.Rules;
using Hasana.Domain.Extensions;
using Hasana.Domain.Reviews;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.MyWork;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Rules;

internal sealed class RuleDates(HasanaDbContext db, IWorkChanges changes, IRuleQueue queue, IOwedAnswers owedAnswers, IChangeActor actor) : IRuleDates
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
        if (date == RuleDate.ReviewDue)
            return ReviewsWaiting(timing, new DaySpan(first, last));

        return from task in db.Tasks.AsNoTracking()
               let counted = date == RuleDate.Due ? task.DueDate : date == RuleDate.Start ? task.StartDate : task.RequestedDate
               where task.ClosedAt == null && counted >= first && counted <= last
                                           && (date != RuleDate.Due || !db.OpenDueDatePauses.Any(pause => pause.TaskId == task.Id))
                                           && Waiting.Any(rule => rule.TriggerDate == date && rule.TriggerDayOffset == offset && rule.TriggerDayUnit == unit
                                                                  && (rule.PersonId != null && rule.PersonId == task.AssigneeId && (rule.CanRunOnSubtasks || task.ParentId == null)
                                                                      || listings.Any(listing => listing.TaskId == task.Id && listing.ProjectId == rule.ProjectId
                                                                                                                       && listing.CanRunOnSubtasks == rule.CanRunOnSubtasks))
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
        WaitingAnswers owed = await owedAnswers.ReadOwedAsync([taskId], cancellationToken);
        long[] keeperIds = owed.OwersOn(taskId).Append(open.AssigneeId ?? 0).Distinct().ToArray();
        List<Rule> personal = await Waiting.AsNoTracking().Where(rule => rule.PersonId != null && keeperIds.Contains(rule.PersonId.Value) && (rule.CanRunOnSubtasks || open.ParentId == null)).ToListAsync(cancellationToken);
        List<RuleDateRun> done = await db.RuleDateRuns.AsNoTracking().Where(run => run.TaskId == taskId).ToListAsync(cancellationToken);
        List<RuleDateCause> causes = await db.RuleDateCauses.AsNoTracking().Where(cause => cause.TaskId == taskId).ToListAsync(cancellationToken);
        bool isPaused = await db.OpenDueDatePauses.AnyAsync(pause => pause.TaskId == taskId, cancellationToken);
        List<ComingDay> coming = rules.Select(rule => days.ComingFor(rule, open)).OfType<ComingDay>().Concat(personal.SelectMany(new KeptTask(open, owed, days).ComingFor))
            .Where(day => !(isPaused && day.Run.Date == RuleDate.Due) && !done.Exists(day.Run.IsSameAs)
                                                                              && !causes.Exists(cause => (cause.RuleId, cause.Date, cause.On) == (day.Rule.Id, day.Run.Date, day.Run.On))).ToList();
        if (coming.Exists(day => day.Day < days.Calendar.Today))
        {
            RuleDayStanding standing = await RuleDayStanding.ReadAsync(db, open, cancellationToken);
            coming.RemoveAll(day => day.Day < days.Calendar.Today && days.Calendar.DayOf(Later(standing.SinceFor(day.Rule), day.HeldSince)) > day.Day);
        }

        db.RuleDateRuns.AddRange(coming.Select(day => day.Run));
        await queue.AddAsync(coming.OrderByDescending(day => day.Run.On).DistinctBy(day => day.Rule.Id).Select(day => new RuleStart(taskId, day.Rule) { DateRun = day.Run }).ToList(), RuleCause.DAY, cancellationToken);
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
                await NoteCausesAsync([after], RuleDateExtensions.OF_TASK.Where(date => date.Of(after) != date.Of(before)).ToList(), cancellationToken);
        }, cancellationToken);

        Task<TaskItem?> ReadAsync() => db.Tasks.AsNoTracking().SingleOrDefaultAsync(task => task.Id == taskId, cancellationToken);
    }, cancellationToken);

    private static DateTimeOffset Later(DateTimeOffset one, DateTimeOffset other) => one > other ? one : other;

    /// <summary>The ids of the open tasks on which a verdict or decision is wanted by one of <paramref name="dates" />, for whose people a Rule of <paramref name="timing" /> has not started yet.</summary>
    private IQueryable<long> ReviewsWaiting(RuleTiming timing, DaySpan dates)
    {
        ((RuleDate date, (int offset, RuleDayUnit unit)), (DateOnly first, DateOnly last)) = (timing, dates);
        IQueryable<TeamMembership> routers = db.TeamMemberships.Where(seat => TeamRoutingExtensions.ADDRESSED_ROLES.Contains(seat.Role));
        IQueryable<ReviewRound> reviews = db.WaitingReviewRounds();
        var asked = reviews.SelectMany(round => round.Deliverable.Reviewers.Where(reviewer => reviewer.IsAwaited), (round, reviewer) => new { round.Deliverable.Review.TaskId, On = round.DueDate, PersonId = (long?)reviewer.PersonId })
            .Concat(reviews.Where(round => round.Deliverable.TeamId != null).Select(round => new { round.Deliverable.Review.TaskId, On = round.DueDate, PersonId = (long?)null }))
            .Concat(db.WaitingDecisionRounds().Select(round => new { round.Request.TaskId, On = round.AnswerBy, PersonId = round.DeciderId }));
        return from task in db.Tasks.AsNoTracking()
               where task.ClosedAt == null
                     && asked.Any(ask => ask.TaskId == task.Id && ask.On >= first && ask.On <= last
                                         && Waiting.Any(rule => rule.PersonId != null && rule.TriggerDate == date && rule.TriggerDayOffset == offset && rule.TriggerDayUnit == unit
                                                                && (ask.PersonId == rule.PersonId || ask.PersonId == null && routers.Any(seat => seat.PersonId == rule.PersonId))
                                                                && (rule.CanRunOnSubtasks || task.ParentId == null)
                                                                && !db.RuleDateRuns.Any(run => run.RuleId == rule.Id && run.TaskId == task.Id && run.Date == date && run.On == ask.On
                                                                                               && run.Offset == offset && run.Unit == unit)))
               select task.Id;
    }

    /// <summary>An open task with the answers waited for on it, and the days to start the Rules of the people for whom it is on My Tasks.</summary>
    private readonly record struct KeptTask(TaskItem Task, WaitingAnswers Owed, DaysToStart Days)
    {
        /// <summary>The days <paramref name="rule" />, one of a person, waits for: one for the Due date while the task is theirs, or one for each date an answer they owe is wanted by.</summary>
        public IEnumerable<ComingDay> ComingFor(Rule rule)
        {
            (TaskItem task, WaitingAnswers owed, DaysToStart days) = this;
            long personId = rule.PersonId!.Value;
            if (rule.TriggerDate != RuleDate.ReviewDue)
                return task.AssigneeId == personId && days.ComingFor(rule, task) is { } day ? [day with { HeldSince = task.AssignedAt ?? task.CreatedAt }] : [];

            return from answer in owed.OwedBy(personId, task.Id)
                   where answer.DueDate is not null
                   group answer.AskedAt by answer.DueDate!.Value
                   into asked
                   let day = days.ComingFor(rule, new CountedDate(task.Id, asked.Key))
                   where day is not null
                   select day with { HeldSince = asked.Min() };
        }
    }
}
