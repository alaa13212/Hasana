using Hasana.Domain.Calendar;
using Hasana.Server.Client.Timelines;

namespace Hasana.Server.Client.CalendarViews;

/// <summary>What a Calendar view standing at <paramref name="Place" /> lays out.</summary>
public sealed record CalendarContents(CalendarPlace Place, WorkingCalendar Calendar)
{
    /// <summary>The dated tasks, those of several days first and then in the order given.</summary>
    public IReadOnlyList<TimelineTask> Tasks { get; private init; } = [];

    /// <summary>The tasks with no Due date, in the order given.</summary>
    public IReadOnlyList<TimelineTask> Unscheduled { get; private init; } = [];

    /// <summary>The dates of a project to flag on their days.</summary>
    public IReadOnlyList<TimelineLine> Flags { get; private init; } = [];

    /// <summary>The same place with what <paramref name="source" /> holds in it.</summary>
    public CalendarContents Of(CalendarSource source) => this with
    {
        Tasks = source.Tasks.Where(task => task.IsDated).OrderByDescending(task => task.Start < task.Due).ToList(),
        Unscheduled = source.Tasks.Where(task => !task.IsDated).ToList(),
        Flags = source.Flags,
    };

    /// <summary>The weeks shown, in order.</summary>
    public IReadOnlyList<CalendarWeek> LayOut() => Place.WeeksIn(Calendar).Select(week => CalendarWeek.From(week, this)).ToList();
}
