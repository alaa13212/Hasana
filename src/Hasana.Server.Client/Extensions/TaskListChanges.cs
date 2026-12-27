using Hasana.Application.HomePages;
using Hasana.Application.Intake;
using Hasana.Application.MyWork;
using Hasana.Application.People;
using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.Server.Client.CalendarViews;
using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Extensions;

/// <summary>Lists of tasks of any project as they stand once a change of the person's is made, before the server says so.</summary>
public static class TaskListChanges
{
    /// <summary>The person's page with <paramref name="change" /> made to its task.</summary>
    public static PersonDetail WithRow(this PersonDetail page, RowChange change) =>
        page.Changing(rows => rows.Changing(row => row.Task.Id != change.TaskId ? row : change.IsRemoval ? null : row.With(change.Make(row.Task))));

    /// <summary>What was found with <paramref name="change" /> made to its task.</summary>
    public static SearchResults WithRow(this SearchResults results, RowChange change) =>
        results.Changing(tasks => tasks.Changing(task => task.Id != change.TaskId ? task : change.IsRemoval ? null : task.Changing(change.Make)));

    /// <summary>The calendar with <paramref name="change" /> made to its task.</summary>
    public static CalendarSource WithRow(this CalendarSource source, RowChange change) =>
        source.Holding(source.Tasks.Changing(task => task.Row.Id != change.TaskId ? task : change.IsRemoval ? null : task.With(change.Make(task.Row))));

    /// <summary>The task with <paramref name="change" /> made to its subtask.</summary>
    public static TaskDetail WithRow(this TaskDetail task, RowChange change) => task.Holding(task.SubtaskSections.WithRow(change));

    /// <summary>The Intakes with <paramref name="change" /> made to its task.</summary>
    public static IReadOnlyList<IntakeGroup> WithRow(this IReadOnlyList<IntakeGroup> groups, RowChange change) =>
        groups.Select(group => change.IsRemoval ? group.Without(new HashSet<long> { change.TaskId }) : group.Changing(row => row.Id == change.TaskId ? row.With(change.Make(TaskRow.Of(row))) : row)).ToList();

    /// <summary>The tasks that wait on others with <paramref name="change" /> made to its task, which leaves once it is closed.</summary>
    public static WaitingTasks WithRow(this WaitingTasks waiting, RowChange change)
    {
        IReadOnlyList<WaitingTask> tasks = waiting.Tasks.Changing(task => task.Row.Task.Id != change.TaskId ? task : change.IsRemoval || change.IsClosing ? null : task with { Row = task.Row.With(change.Make(task.Row.Task)) });
        return new WaitingTasks(waiting.TotalCount - waiting.Tasks.Count + tasks.Count, tasks);
    }

    /// <summary>The deadlines with <paramref name="change" /> made to its task, which leaves once it is closed.</summary>
    public static WidgetDeadlines WithRow(this WidgetDeadlines deadlines, RowChange change) =>
        deadlines with { Items = deadlines.Items.Changing(item => item.Task?.Id != change.TaskId ? item : change.IsRemoval || change.IsClosing ? null : item.With(change.Make(item.Task!))) };

    /// <summary>The Intakes with what <paramref name="made" /> of the open task changes of its row.</summary>
    public static IReadOnlyList<IntakeGroup> Following(this IReadOnlyList<IntakeGroup> groups, MadeChange<TaskDetail> made) =>
        groups.Select(group => made.After.IsBeingDeleted
            ? group.Without(new HashSet<long> { made.After.Id })
            : group.Changing(row => row.Id == made.After.Id ? row.Following(made.Before, made.After) : row)).ToList();

    /// <summary>What <paramref name="change" /> makes of each item, without those it makes null.</summary>
    private static List<T> Changing<T>(this IReadOnlyList<T> items, Func<T, T?> change) where T : class => items.Select(change).OfType<T>().ToList();
}
