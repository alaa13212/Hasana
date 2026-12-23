using Hasana.Domain.Calendar;
using Hasana.Domain.Views;
using Hasana.Server.Client.Timelines;

namespace Hasana.Server.Client.CalendarViews;

/// <summary>One week of a Calendar view.</summary>
/// <param name="Runs">The tasks with room in the week, in the order their days come.</param>
/// <param name="LaneCount">How many lanes they stand in.</param>
public sealed record CalendarWeek(DateOnly First, IReadOnlyList<CalendarDay> Days, IReadOnlyList<CalendarRun> Runs, int LaneCount)
{
    /// <summary>The most lanes a week of a month shows; a week on its own shows every one.</summary>
    public const int MONTH_LANES = 4;

    /// <summary>Whether any of the days has tasks there is no room for.</summary>
    public bool IsFull => Days.Any(day => day.HiddenCount > 0);

    /// <summary>The week that starts on <paramref name="first" />, of <paramref name="contents" />.</summary>
    public static CalendarWeek From(DateOnly first, CalendarContents contents)
    {
        int most = contents.Place.Span == CalendarSpan.Week ? int.MaxValue : MONTH_LANES;
        List<CalendarRun> runs = LayOut(contents.Tasks, first);
        List<CalendarRun> shown = runs.Where(run => run.Lane < most).OrderBy(run => run.Span.FirstDay).ThenBy(run => run.Lane).ToList();
        CalendarDay[] days = Enumerable.Range(0, WorkingCalendar.DAYS_IN_WEEK).Select(index =>
        {
            DateOnly date = first.AddDays(index);
            return new CalendarDay(date, runs.Where(run => run.Span.Holds(index)).Select(run => run.Task).ToList(), runs.Count(run => run.Lane >= most && run.Span.Holds(index)))
            {
                Flags = contents.Flags.Where(flag => flag.Date == date).ToList(),
                IsOutside = !contents.Place.IsOwnDay(date),
                IsDayOff = !contents.Calendar.IsWorkingDay(date),
                IsToday = date == contents.Calendar.Today,
            };
        }).ToArray();
        return new CalendarWeek(first, days, shown, shown.Count == 0 ? 0 : shown.Max(run => run.Lane) + 1);
    }

    /// <summary>The <paramref name="tasks" /> that run in the week starting on <paramref name="first" />, in their order, each in the first lane free on all its days.</summary>
    private static List<CalendarRun> LayOut(IReadOnlyList<TimelineTask> tasks, DateOnly first)
    {
        DateOnly last = WorkingCalendar.EndOfWeek(first);
        List<CalendarRun> runs = new();
        foreach (TimelineTask task in tasks.Where(task => task.Start <= last && task.Due >= first))
        {
            AgendaSpan span = AgendaSpan.Of(task, first.DayNumber);
            HashSet<int> taken = runs.Where(run => run.Span.Meets(span)).Select(run => run.Lane).ToHashSet();
            int lane = 0;
            while (taken.Contains(lane))
                lane++;

            runs.Add(new CalendarRun(task, span, lane) { HasBegun = task.Start < first, IsGoingOn = task.Due > last });
        }

        return runs;
    }
}
