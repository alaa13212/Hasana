using Hasana.Application.Projects;
using Hasana.Domain.Calendar;
using Hasana.Server.Client.Timelines;

namespace Hasana.Server.Client.CalendarViews;

/// <summary>What a Calendar view standing at <paramref name="Place" /> lays out.</summary>
public sealed record CalendarContents(CalendarPlace Place, WorkingCalendar Calendar)
{
    /// <summary>The dated tasks, those of several days first and then in the project's order.</summary>
    public IReadOnlyList<TimelineTask> Tasks { get; private init; } = [];

    /// <summary>The tasks with no Due date, in the project's order.</summary>
    public IReadOnlyList<TimelineTask> Unscheduled { get; private init; } = [];

    /// <summary>The project's start date and Target finish, those set.</summary>
    public IReadOnlyList<TimelineLine> Flags { get; private init; } = [];

    /// <summary>The same place with the tasks and dates of <paramref name="detail" /> in it.</summary>
    public CalendarContents Of(ProjectDetail detail)
    {
        TimelineTasks tasks = new(detail);
        return this with
        {
            Tasks = tasks.Dated.Select(task => task.LeftToItsOwner()).OrderByDescending(task => task.Start < task.Due).ToList(),
            Unscheduled = tasks.Unscheduled.Select(task => task.LeftToItsOwner()).ToList(),
            Flags = TimelineLine.ListOf(detail.Dates).Where(line => line.Flag is not null).ToList(),
        };
    }

    /// <summary>The weeks shown, in order.</summary>
    public IReadOnlyList<CalendarWeek> LayOut() => Place.WeeksIn(Calendar).Select(week => CalendarWeek.From(week, this)).ToList();
}
