using Hasana.Domain.Calendar;
using Hasana.Domain.Extensions;

namespace Hasana.Server.Client.Timelines;

/// <summary>One week of a Timeline's agenda and the tasks that run in it, the earliest to start first.</summary>
/// <param name="First">The day the week starts, or the calendar's first day in the week it falls in.</param>
/// <param name="FromThisWeek">How many weeks after this week it comes; negative for an earlier one.</param>
public sealed record AgendaWeek(DateOnly First, int FromThisWeek, IReadOnlyList<AgendaEntry> Entries)
{
    /// <summary>How many weeks from this week, either way, a task is listed in between the week it starts and the week it is due.</summary>
    private const int MAX_WEEKS_AWAY = 156;

    /// <summary>The element id of the week.</summary>
    public string Id => $"agenda-week-{First.ToIsoDate()}";

    /// <summary>The weeks in which any of <paramref name="tasks" />, all dated, runs, in order, each task in every week from its start to its Due date.</summary>
    public static IReadOnlyList<AgendaWeek> ListOf(IEnumerable<TimelineTask> tasks, WorkingCalendar calendar)
    {
        int thisWeek = calendar.StartOfWeek(calendar.Today).DayNumber;
        return tasks.OrderBy(task => task.Start)
            .SelectMany(task => WeeksOf(task, thisWeek).Select(week => (Week: week, Task: task)))
            .GroupBy(run => run.Week, run => run.Task)
            .OrderBy(week => week.Key)
            .Select(week => From(week, thisWeek + week.Key * WorkingCalendar.DAYS_IN_WEEK))
            .ToList();
    }

    /// <summary>The week of <paramref name="tasks" />, which starts on the day numbered <paramref name="start" />.</summary>
    private static AgendaWeek From(IGrouping<int, TimelineTask> tasks, int start) =>
        new(DateOnly.FromDayNumber(Math.Max(start, DateOnly.MinValue.DayNumber)), tasks.Key, tasks.Select(task => new AgendaEntry(task, SpanIn(task, start))).ToList());

    /// <summary>The weeks <paramref name="task" /> runs in, counted from the one that starts on the day numbered <paramref name="thisWeek" />.</summary>
    private static IEnumerable<int> WeeksOf(TimelineTask task, int thisWeek)
    {
        int first = WeekOf(task.Start, thisWeek);
        int last = WeekOf(task.Due, thisWeek);
        yield return first;
        for (int week = Math.Max(first + 1, -MAX_WEEKS_AWAY); week < last && week <= MAX_WEEKS_AWAY; week++)
            yield return week;

        if (last > first)
            yield return last;
    }

    private static int WeekOf(DateOnly day, int thisWeek) => (int)Math.Floor((day.DayNumber - thisWeek) / (double)WorkingCalendar.DAYS_IN_WEEK);

    /// <summary>The days of <paramref name="task" /> in the week that starts on the day numbered <paramref name="start" />.</summary>
    private static AgendaSpan SpanIn(TimelineTask task, int start)
    {
        int first = Math.Max(task.Start.DayNumber - start, 0);
        int last = Math.Min(task.Due.DayNumber - start, WorkingCalendar.DAYS_IN_WEEK - 1);
        return new AgendaSpan(first, last - first + 1);
    }
}
