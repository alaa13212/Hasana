using Hasana.Application.Tasks;

namespace Hasana.Application.TaskCalendars;

/// <summary>A task as a calendar across projects shows it.</summary>
public sealed record CalendarTaskView(TaskRow Task)
{
    /// <summary>The project whose page shows the task; null when the caller may read none that does.</summary>
    public long? ProjectId { get; init; }

    /// <summary>The name of the project with <see cref="ProjectId" />; null for none.</summary>
    public string? ProjectName { get; init; }

    /// <summary>The name of the task it is a subtask of; null for none, or for one the caller may not read.</summary>
    public string? ParentName { get; init; }

    /// <summary>What the caller may do to the dates of the task; null for a closed one.</summary>
    public TaskDateRights? DateRights { get; init; }

    /// <summary>Whether the caller may change the task, and so its status.</summary>
    public bool CanChange { get; init; }

    /// <summary>Whether the dates of the task break a dependency on a task the caller may read.</summary>
    public bool IsInConflict { get; init; }

    /// <summary>The task of <paramref name="row" /> with what <paramref name="readout" /> read of it.</summary>
    public static CalendarTaskView From(TaskRow row, CalendarTaskReadout readout) => new(row)
    {
        ProjectId = readout.ProjectId,
        ProjectName = readout.ProjectName,
        ParentName = readout.ParentName,
        DateRights = readout.DateRights,
        CanChange = readout.CanChange,
        IsInConflict = readout.IsInConflict,
    };
}
