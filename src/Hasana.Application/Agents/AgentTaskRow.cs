using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;

// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>
///     A task as an agent's list shows it. <c>Project</c> is null where no readable project page shows it, <c>Section</c> where the task sits in none there, and <c>Part</c> where the
///     list is not My Tasks. <c>Likes</c> and <c>Appreciations</c> are null where they were not read. On My Tasks, <c>Section</c> names one of the person's own sections or Recently assigned.
/// </summary>
public sealed record AgentTaskRow(long Id, string Name, WorkStatus Status, string? StatusName, string? Assignee, DateOnly? DueDate, DateOnly? StartDate, string? Project, string? Section, AgentMyTasksPart? Part, bool IsMilestone = false, AgentLikes? Likes = null, IReadOnlyList<AgentAppreciation>? Appreciations = null)
{
    /// <summary>The row of <paramref name="task" />, with what <paramref name="readout" /> read beside it.</summary>
    public static AgentTaskRow From(TaskRow task, AgentListedTaskReadout readout) =>
        new(task.Id, task.Name, task.Status, task.StatusName, task.Assignee?.Name, task.DueDate, task.StartDate, readout.Place.Project, readout.Place.Section, readout.Place.Part, task.IsMilestone, AgentLikes.From(task.Likes),
            readout.Appreciations.Select(AgentAppreciation.From).ToList());

    /// <summary>The row of a task a search found.</summary>
    public static AgentTaskRow From(TaskResult task) => From(task, AgentTaskReadout.NONE);

    /// <summary>The row of a task a search found, with what <paramref name="readout" /> read beside it.</summary>
    public static AgentTaskRow From(TaskResult task, AgentTaskReadout readout) =>
        new(task.Id, task.Name, task.Status, task.StatusName, readout.Assignee, readout.DueDate, readout.StartDate, task.ProjectName, readout.Section, Part: null, Likes: AgentLikes.From(readout.Likes),
            Appreciations: readout.Appreciations?.Select(AgentAppreciation.From).ToList());
}
