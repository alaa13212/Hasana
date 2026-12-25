namespace Hasana.Application.Tasks;

/// <summary>What the caller may do to the dates of an open task: change them, and, once it has a Due date, give it a Start date or change the one it has.</summary>
/// <param name="TeamName">The team whose lead and Dispatchers may change them; null when the task is in no team and another project owns it.</param>
public sealed record TaskDateRights(long TaskId, bool CanChange, bool CanChangeStart, string? TeamName)
{
    /// <summary>Whether another project than the one shown owns the task; false where no project is shown.</summary>
    public bool IsOfAnotherProject { get; init; }

    /// <summary>What a change of the dates reaches besides them.</summary>
    public TaskDateStakes Stakes { get; init; }

    /// <summary>What the reader <paramref name="readout" /> names may do to the dates of <paramref name="task" />.</summary>
    public static TaskDateRights From(OpenTask task, TaskDateReadout readout) =>
        new(task.Id, task.Standing.MayChange(readout.Reader, readout.TeamRights), task.Standing.MayChangeStartDate(readout.Reader, readout.TeamRights), task.TeamName)
        {
            IsOfAnotherProject = task.IsOfAnotherProject,
            Stakes = TaskDateStakes.From(task, readout.Reader),
        };
}
