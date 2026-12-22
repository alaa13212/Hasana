using Hasana.Domain.Calendar;
using Hasana.Domain.Extensions;

namespace Hasana.Server.Client.Timelines;

/// <summary>One week of a Timeline's agenda and the tasks that run in it, the earliest to start first.</summary>
/// <param name="First">The day the week starts, or the calendar's first day in the week it falls in.</param>
/// <param name="FromThisWeek">How many weeks after this week it comes; negative for an earlier one.</param>
public sealed record AgendaWeek(DateOnly First, int FromThisWeek, IReadOnlyList<AgendaEntry> Entries)
{
    /// <summary>The element id of the week.</summary>
    public string Id => $"agenda-week-{First.ToIsoDate()}";

    /// <summary>The weeks in which any of <paramref name="tasks" />, all dated, runs, in order, each task in every week from its start to its Due date; one whose dates count as mistyped only in the first, the last and those a Timeline reaches.</summary>
    public static IReadOnlyList<AgendaWeek> ListOf(IEnumerable<TimelineTask> tasks, WorkingCalendar calendar)
    {
        int thisWeek = calendar.StartOfWeek(calendar.Today).DayNumber;
        return tasks.OrderBy(task => task.Start)
            .SelectMany(task => WeeksOf(task, calendar).Select(week => (Week: week, Task: task)))
            .GroupBy(run => run.Week, run => run.Task)
            .OrderBy(week => week.Key)
            .Select(week => From(week, thisWeek + week.Key * WorkingCalendar.DAYS_IN_WEEK))
            .ToList();
    }

    /// <summary>The week of <paramref name="tasks" />, which starts on the day numbered <paramref name="start" />.</summary>
    private static AgendaWeek From(IGrouping<int, TimelineTask> tasks, int start) =>
        new(DateOnly.FromDayNumber(Math.Max(start, DateOnly.MinValue.DayNumber)), tasks.Key, tasks.Select(task => new AgendaEntry(task, SpanIn(task, start))).ToList());

    /// <summary>The weeks <paramref name="task" /> is listed in, counted from this week.</summary>
    private static IEnumerable<int> WeeksOf(TimelineTask task, WorkingCalendar calendar)
    {
        DateOnly today = calendar.Today;
        int thisWeek = calendar.StartOfWeek(today).DayNumber;
        int first = WeekOf(task.Start, thisWeek);
        int last = WeekOf(task.Due, thisWeek);
        (int from, int to) = task.IsTooLong
            ? (Math.Max(first, WeekOf(today.AddYears(-TimelineScale.MAX_YEARS), thisWeek)), Math.Min(last, WeekOf(today.AddYears(TimelineScale.MAX_YEARS), thisWeek)))
            : (first, last);
        yield return first;
        for (int week = Math.Max(first + 1, from); week <= to && week < last; week++)
            yield return week;

        if (last > first)
            yield return last;
    }

    /// <summary>The week <paramref name="day" /> falls in, counted from the one that starts on the day numbered <paramref name="thisWeek" />.</summary>
    private static int WeekOf(DateOnly day, int thisWeek) => (int)Math.Floor((day.DayNumber - thisWeek) / (double)WorkingCalendar.DAYS_IN_WEEK);

    /// <summary>The days of <paramref name="task" /> in the week that starts on the day numbered <paramref name="start" />.</summary>
    private static AgendaSpan SpanIn(TimelineTask task, int start)
    {
        int first = Math.Max(task.Start.DayNumber - start, 0);
        int last = Math.Min(task.Due.DayNumber - start, WorkingCalendar.DAYS_IN_WEEK - 1);
        return new AgendaSpan(first, last - first + 1);
    }
}
