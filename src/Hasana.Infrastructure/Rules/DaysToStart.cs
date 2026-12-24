using Hasana.Domain.Calendar;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Rules;

/// <summary>The <paramref name="Days" /> to start Rules for, none after today, in <paramref name="Calendar" />.</summary>
internal readonly record struct DaysToStart(DaySpan Days, WorkingCalendar Calendar)
{
    /// <summary>The day <paramref name="rule" /> waits for on <paramref name="task" /> when it is one of the days; null for another day or none.</summary>
    public ComingDay? ComingFor(Rule rule, TaskItem task)
    {
        if (rule.Trigger.Day is not { } day || RuleDateRun.For(rule, task) is not { } run || !day.DatesReaching(Days, Calendar).Contains(run.On))
            return null;

        return new ComingDay(rule, day.From(run.On, Calendar), run);
    }
}
