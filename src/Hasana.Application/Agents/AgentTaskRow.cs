using Hasana.Application.MyWork;
using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Agents;

/// <summary>A task as an agent's list shows it; <c>Project</c> is null where no readable project page shows it, <c>Group</c> where the list has no groups.</summary>
public sealed record AgentTaskRow(long Id, string Name, WorkStatus Status, string? StatusName, string? Assignee, DateOnly? DueDate, string? Project, string? Group)
{
    /// <summary>The row of <paramref name="task" /> listed under <paramref name="project" />.</summary>
    public static AgentTaskRow From(TaskRow task, string? project) =>
        new(task.Id, task.Name, task.Status, task.StatusName, task.Assignee?.Name, task.DueDate, project, null);

    /// <summary>The row of a task a search found.</summary>
    public static AgentTaskRow From(TaskResult task) => new(task.Id, task.Name, task.Status, task.StatusName, null, null, task.ProjectName, null);

    /// <summary>The row of a task of My Tasks in <paramref name="group" />.</summary>
    public static AgentTaskRow From(MyTaskRow row, string group) => From(row.Task, null) with { Group = group };
}
