using Hasana.Application.Calendar;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Calendar;
using Hasana.Domain.Extensions;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.Shifting;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Rules;

internal sealed class RuleDateSetter(
    HasanaDbContext db,
    IDateShifts shifts,
    ITaskAccess access,
    ITaskDateService dates,
    ITaskService tasks,
    IWorkingCalendarService calendars,
    IChangeActor actor,
    TimeProvider clock) : IRuleDateSetter
{
    public Task SetAsync(RuleDeed deed, CancellationToken cancellationToken) =>
        shifts.ChangeWithDependentsAsync(new ShiftRoots([deed.TaskId], () => Task.FromResult(true)), async _ =>
        {
            TaskItem task = await access.RequireReadAsync(deed.TaskId, cancellationToken);
            Dictionary<RuleDate, DateOnly?> before = Enum.GetValues<RuleDate>().ToDictionary(date => date, date => date.Of(task));
            DateOnly? day = deed.Effect.Kind == RuleActionKind.ClearDate ? null : await CountAsync(deed.Effect, task, cancellationToken);
            await ChangeAsync(deed.Effect.Date, new TaskDateForm { TaskId = task.Id, Date = day }, cancellationToken);
            await KeepFromStartingAsync(await access.RequireReadAsync(deed.TaskId, cancellationToken), before, cancellationToken);
        }, cancellationToken);

    /// <summary>Makes <paramref name="change" /> to the task's <paramref name="date" />.</summary>
    private Task ChangeAsync(RuleDate? date, TaskDateForm change, CancellationToken cancellationToken) => date switch
    {
        RuleDate.Due => dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(change.TaskId, change.Date), cancellationToken),
        RuleDate.Start => dates.ChangeDatesAsync(ChangeDatesForm.ForStartDate(change.TaskId, change.Date), cancellationToken),
        RuleDate.Requested => tasks.SetRequestedDateAsync(change, cancellationToken),
        _ => throw new ArgumentOutOfRangeException(nameof(date)),
    };

    /// <summary>The day <paramref name="effect" /> gives <paramref name="task" />, counted from today or from the date it names.</summary>
    private async Task<DateOnly> CountAsync(RuleEffect effect, TaskItem task, CancellationToken cancellationToken)
    {
        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        DateOnly from = effect.CountedFrom is { } named ? named.Of(task) ?? throw new RefusedException(Refusal.RuleDateMissing) : calendar.Today;
        return effect.Day!.Value.From(from, calendar);
    }

    /// <summary>Marks each Rule that led to the change as started for those dates of <paramref name="task" /> it counts from that are no longer as <paramref name="before" />.</summary>
    private async Task KeepFromStartingAsync(TaskItem task, Dictionary<RuleDate, DateOnly?> before, CancellationToken cancellationToken)
    {
        if (actor.Rule is not { } mark)
            return;

        long[] chain = mark.Cause.Through(mark.RuleId).Chain;
        List<Rule> waiting = await db.Rules.Standing().AsNoTracking().Where(rule => chain.Contains(rule.Id) && rule.TriggerKind == RuleTriggerKind.DateComing).ToListAsync(cancellationToken);
        List<RuleDateRun> done = await db.RuleDateRuns.AsNoTracking().Where(run => run.TaskId == task.Id && chain.Contains(run.RuleId)).ToListAsync(cancellationToken);
        db.RuleDateRuns.AddRange(waiting.Select(rule => RuleDateRun.For(rule, task)).OfType<RuleDateRun>().Where(run => run.On != before[run.Date] && !done.Exists(run.IsSameAs)));
    }
}
