using Hasana.Domain.Calendar;
using Hasana.Domain.Extensions;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Rules;

/// <summary>The <paramref name="Days" /> to start Rules for, none after today, in <paramref name="Calendar" />.</summary>
internal readonly record struct DaysToStart(DaySpan Days, WorkingCalendar Calendar)
{
    /// <summary>The day <paramref name="rule" /> waits for on <paramref name="task" /> when it is one of the days; null for another day or none.</summary>
    public ComingDay? ComingFor(Rule rule, TaskItem task)
    {
        if (rule.Trigger is not { Date: { } date, Day: { } day } || date.Of(task) is not { } counted || !day.DatesReaching(Days, Calendar).Contains(counted))
            return null;

        RuleDateRun run = new() { RuleId = rule.Id, TaskId = task.Id, Date = date, On = counted, Offset = day.Offset, Unit = day.Unit };
        return new ComingDay(rule, day.From(counted, Calendar), run);
    }
}
