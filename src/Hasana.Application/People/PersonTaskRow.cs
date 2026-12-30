using Hasana.Application.Tasks;

namespace Hasana.Application.People;

/// <summary>
///     A task as its assignee's page lists it, with the project whose page shows it and its name, both null when the reader may read none that lists it, and
///     whether the reader may change the task.
/// </summary>
public sealed record PersonTaskRow(TaskRow Task, long? ProjectId, string? ProjectName, bool CanChange) : ITaskRowHolder
{
    /// <summary>The row with <paramref name="task" /> in place of its own.</summary>
    public PersonTaskRow With(TaskRow task) => this with { Task = task };

    /// <summary>The row of <paramref name="task" /> with what <paramref name="readout" /> read beside it.</summary>
    public static PersonTaskRow From(TaskRow task, PersonTaskReadout readout) => new(task.Counting(readout.SubtaskCount), readout.ProjectId, readout.ProjectName, readout.CanChange);
}
