using Hasana.Application.Projects;
using Hasana.Application.TaskCalendars;
using Hasana.Server.Client.Timelines;

namespace Hasana.Server.Client.CalendarViews;

/// <summary>What a Calendar view has to show: <paramref name="Tasks" />, dated or not, in order.</summary>
public sealed record CalendarSource(IReadOnlyList<TimelineTask> Tasks)
{
    /// <summary>The dates of the project shown to flag on their days; none away from a project.</summary>
    public IReadOnlyList<TimelineLine> Flags { get; private init; } = [];

    /// <summary>The id of the project shown; null away from a project.</summary>
    public long? ProjectId { get; private init; }

    /// <summary>The ids of the tasks whose dates break a dependency.</summary>
    public IReadOnlySet<long> TaskIdsInConflict { get; private init; } = new HashSet<long>();

    /// <summary>The tasks of the project <paramref name="detail" /> shows, with its start date and Target finish.</summary>
    public static CalendarSource From(ProjectDetail detail)
    {
        TimelineTasks tasks = new(detail);
        return new CalendarSource(tasks.Dated.Concat(tasks.Unscheduled).Select(task => task.LeftToItsOwner() with { CanComplete = detail.CanEdit }).ToList())
        {
            ProjectId = detail.Id,
            Flags = TimelineLine.ListOf(detail.Dates).Where(line => line.Flag is not null).ToList(),
            TaskIdsInConflict = detail.Dependencies.FindTaskIdsInConflict(),
        };
    }

    /// <summary><paramref name="tasks" /> of any project.</summary>
    public static CalendarSource From(IReadOnlyList<CalendarTaskView> tasks) => From(tasks, []);

    /// <summary>The reader's own tasks, followed by what they owe on tasks.</summary>
    public static CalendarSource From(MyCalendar mine) => From(mine.Tasks, mine.Owed);

    /// <summary>The source with <paramref name="tasks" /> in place of its own.</summary>
    public CalendarSource Holding(IReadOnlyList<TimelineTask> tasks) => this with { Tasks = tasks };

    private static CalendarSource From(IReadOnlyList<CalendarTaskView> tasks, IReadOnlyList<OwedOnDay> owed) =>
        new([.. tasks.Select(TimelineTask.From), .. owed.Select(TimelineTask.From)])
        {
            TaskIdsInConflict = tasks.Where(shown => shown.IsInConflict).Select(shown => shown.Task.Id).ToHashSet(),
        };
}
