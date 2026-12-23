using Hasana.Application.Tasks;

namespace Hasana.Server.Client.Components;

/// <summary>A task whose dates a picker shows, and what the reader may do to them.</summary>
public sealed record DatedTask(long Id, DateRange Dates)
{
    /// <summary>Whether the reader may change the Due date, or a Milestone's plain date.</summary>
    public bool CanChange { get; private init; }

    /// <summary>Whether the reader may give the task a Start date, beside the Due date it has or the one they pick with it.</summary>
    public bool CanHaveStart { get; private init; }

    /// <summary>The dates of the task a pane shows.</summary>
    public static DatedTask From(TaskDetail task) => new(task.Id, new DateRange(task.StartDate, task.DueDate))
    {
        CanChange = task.CanEditDueDate,
        CanHaveStart = task.CanEditStartDate || task is { CanEditDueDate: true, DueDate: null, IsMilestone: false, Assignee: not null },
    };

    /// <summary>The dates of the task a row shows, with <paramref name="rights" /> to it; nothing to change without any.</summary>
    public static DatedTask From(TaskRow task, TaskRowRights? rights) => new(task.Id, new DateRange(task.StartDate, task.DueDate))
    {
        CanChange = rights?.CanChangeDates == true,
        CanHaveStart = rights is not null && (rights.CanChangeStart || (rights.CanChangeDates && task is { DueDate: null, IsMilestone: false, IsInIntake: false, Assignee: not null })),
    };

    /// <summary>The form that saves whichever of the two dates <paramref name="picked" /> changes; the Start date goes with a cleared Due date.</summary>
    public ChangeDatesForm FormFor(DateRange picked) => new()
    {
        TaskId = Id,
        Due = picked.End == Dates.End ? null : new DateUpdate(picked.End),
        Start = picked.End is null || picked.Start == Dates.Start ? null : new DateUpdate(picked.Start),
    };
}
