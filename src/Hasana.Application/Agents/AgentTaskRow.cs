using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;

// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>A task as an agent's list shows it; <c>Project</c> is null where no readable project page shows it, <c>Section</c> where the task sits in none there, <c>Part</c> where the list is not My Tasks.</summary>
public sealed record AgentTaskRow(long Id, string Name, WorkStatus Status, string? StatusName, string? Assignee, DateOnly? DueDate, DateOnly? StartDate, string? Project, string? Section, AgentMyTasksPart? Part)
{
    /// <summary>The row of <paramref name="task" />, listed where <paramref name="listing" /> says.</summary>
    public static AgentTaskRow From(TaskRow task, AgentTaskListing listing) =>
        new(task.Id, task.Name, task.Status, task.StatusName, task.Assignee?.Name, task.DueDate, task.StartDate, listing.Project, listing.Section, Part: null);

    /// <summary>The row of <paramref name="task" />, listed in <paramref name="part" /> of My Tasks.</summary>
    public static AgentTaskRow InPart(TaskRow task, AgentMyTasksPart part) =>
        new(task.Id, task.Name, task.Status, task.StatusName, task.Assignee?.Name, task.DueDate, task.StartDate, Project: null, Section: null, part);

    /// <summary>The row of a task a search found.</summary>
    public static AgentTaskRow From(TaskResult task) => From(task, AgentTaskReadout.NONE);

    /// <summary>The row of a task a search found, with what <paramref name="readout" /> read beside it.</summary>
    public static AgentTaskRow From(TaskResult task, AgentTaskReadout readout) =>
        new(task.Id, task.Name, task.Status, task.StatusName, readout.Assignee, readout.DueDate, readout.StartDate, task.ProjectName, readout.Section, Part: null);
}
