using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>What the caller may do to the dates of an open task with a Due date: change them, and give it a Start date or change the one it has.</summary>
/// <param name="TeamName">The team whose lead and Dispatchers may change them; null when the task is in no team and another project owns it.</param>
public sealed record TaskDateRights(long TaskId, bool CanChange, bool CanChangeStart, string? TeamName)
{
    /// <summary>What the reader <paramref name="readout" /> names may do to the dates of <paramref name="task" />, whose teams are loaded.</summary>
    public static TaskDateRights From(TaskItem task, TaskDateReadout readout)
    {
        bool canChange = task.MayChangeDates(readout.Reader, readout.TeamRights);
        string? teamName = task.AssigneeTeam?.Name ?? (task.ProjectId == readout.ProjectId ? task.Project.Team.Name : null);
        return new TaskDateRights(task.Id, canChange, canChange && task.CanHaveStartDate, teamName);
    }
}
