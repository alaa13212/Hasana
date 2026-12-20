using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;

// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>A task as an agent's list shows it; <c>Project</c> is null where no readable project page shows it, <c>Section</c> where the task sits in none there, <c>Part</c> where the list is not My Tasks.</summary>
public sealed record AgentTaskRow(long Id, string Name, WorkStatus Status, string? StatusName, string? Assignee, DateOnly? DueDate, DateOnly? StartDate, string? Project, string? Section, AgentMyTasksPart? Part, bool IsMilestone = false)
{
    /// <summary>The row of <paramref name="task" />, listed under <paramref name="project" />.</summary>
    public static AgentTaskRow From(TaskRow task, string? project) =>
        new(task.Id, task.Name, task.Status, task.StatusName, task.Assignee?.Name, task.DueDate, task.StartDate, project, Section: null, Part: null, task.IsMilestone);

    /// <summary>The row of a task a search found.</summary>
    public static AgentTaskRow From(TaskResult task) => new(task.Id, task.Name, task.Status, task.StatusName, Assignee: null, DueDate: null, StartDate: null, task.ProjectName, Section: null, Part: null);
}
