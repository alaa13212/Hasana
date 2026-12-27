using Hasana.Application.People;
using Hasana.Application.Tasks;
using Hasana.Domain.People;

namespace Hasana.Application.HomePages;

/// <summary>A day something is due, and whose it is: the person's, or the team's when <c>Person</c> is null.</summary>
/// <param name="ItemId">The id of the task, project or goal.</param>
public sealed record WidgetDeadline(DeadlineKind Kind, long ItemId, string Name, DateOnly Day, PersonSummary? Person, string TeamName)
{
    /// <summary>The project whose page shows the task, by name; null when the reader may read none, and for a project or a goal.</summary>
    public string? ProjectName { get; init; }

    /// <summary>The id of the project named by <see cref="ProjectName" />; null for none.</summary>
    public long? ProjectId { get; init; }

    /// <summary>The task as a list shows it; null for a project or a goal.</summary>
    public TaskRow? Task { get; init; }

    /// <summary>Whether the reader may change the task.</summary>
    public bool CanChange { get; init; }

    /// <summary>The Due date of <paramref name="task" />, with what <paramref name="readout" /> read beside it.</summary>
    public static WidgetDeadline OfTask(TaskRow task, WidgetDeadlineTask readout) =>
        new(task.IsMilestone ? DeadlineKind.Milestone : DeadlineKind.Task, task.Id, task.Name, task.DueDate!.Value, task.Assignee, readout.TeamName)
        {
            ProjectName = readout.ProjectName,
            ProjectId = readout.ProjectId,
            Task = task,
            CanChange = readout.CanChange,
        };

    /// <summary>The Due date of the same task as <paramref name="task" /> has it.</summary>
    public WidgetDeadline With(TaskRow task) => this with { Task = task };

    /// <summary>What <paramref name="item" /> has due.</summary>
    public static WidgetDeadline Of(WidgetDeadlineItem item, (DeadlineKind Kind, DateOnly Day) due) =>
        new(due.Kind, item.Id, item.Name, due.Day, item.Owner is null ? null : PersonSummary.From(item.Owner), item.TeamName);
}

/// <summary>What is read beside a task's row: its team, the project whose page shows it, null for none, and whether the reader may change it.</summary>
public readonly record struct WidgetDeadlineTask(string TeamName, string? ProjectName, bool CanChange)
{
    /// <summary>The id of the project whose page shows the task; null for none.</summary>
    public long? ProjectId { get; init; }
}

/// <summary>A project or goal that has something due, with its owner, null for none, and its team.</summary>
public sealed record WidgetDeadlineItem(long Id, string Name, Person? Owner, string TeamName);
