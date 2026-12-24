using Hasana.Domain.Calendar;
using Hasana.Domain.Extensions;

namespace Hasana.Server.Client.Timelines;

/// <summary>The days a task runs in one week of a Timeline's agenda or of a Calendar view.</summary>
/// <param name="FirstDay">The first of them, counted from 0 on the day the week starts.</param>
/// <param name="Days">How many they are.</param>
public readonly record struct AgendaSpan(int FirstDay, int Days)
{
    /// <summary>The style that puts the task's bar on these days.</summary>
    public string Place => $"--day: {FirstDay.ToInvariantString()}; --days: {Days.ToInvariantString()}";

    /// <summary>The days of <paramref name="task" />, which runs in that week, in the week that starts on the day numbered <paramref name="start" />.</summary>
    public static AgendaSpan Of(TimelineTask task, int start)
    {
        int first = Math.Max(task.Start.DayNumber - start, 0);
        int last = Math.Min(task.Due.DayNumber - start, WorkingCalendar.DAYS_IN_WEEK - 1);
        return new AgendaSpan(first, last - first + 1);
    }

    /// <summary>Whether <paramref name="day" />, counted from 0 on the day the week starts, is one of these days.</summary>
    public bool Holds(int day) => day >= FirstDay && day < FirstDay + Days;

    /// <summary>Whether any of these days is one of <paramref name="other" />'s.</summary>
    public bool Meets(AgendaSpan other) => FirstDay < other.FirstDay + other.Days && other.FirstDay < FirstDay + Days;
}
