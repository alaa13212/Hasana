using Hasana.Application.Calendar;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Calendar;
using Hasana.Domain.Extensions;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Shifting;
using Hasana.Infrastructure.Tasks;

namespace Hasana.Infrastructure.Rules;

internal sealed class RuleDateSetter(
    IDateShifts shifts,
    ITaskAccess access,
    ITaskDateService dates,
    ITaskService tasks,
    IWorkingCalendarService calendars,
    IRuleDates waiting,
    TimeProvider clock) : IRuleDateSetter
{
    public Task SetAsync(RuleDeed deed, CancellationToken cancellationToken) =>
        shifts.ChangeWithDependentsAsync(new ShiftRoots([deed.TaskId], () => Task.FromResult(true)), async _ =>
        {
            TaskItem task = await access.RequireReadAsync(deed.TaskId, cancellationToken);
            Dictionary<RuleDate, DateOnly?> before = Enum.GetValues<RuleDate>().ToDictionary(date => date, date => date.Of(task));
            DateOnly? day = deed.Effect.Kind == RuleActionKind.ClearDate ? null : await CountAsync(deed.Effect, task, cancellationToken);
            await ChangeAsync(deed.Effect.Date, new TaskDateForm { TaskId = task.Id, Date = day }, cancellationToken);
            TaskItem changed = await access.RequireReadAsync(deed.TaskId, cancellationToken);
            await waiting.KeepFromStartingAsync([changed], before.Where(pair => pair.Key.Of(changed) != pair.Value).Select(pair => pair.Key).ToList(), cancellationToken);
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
}
