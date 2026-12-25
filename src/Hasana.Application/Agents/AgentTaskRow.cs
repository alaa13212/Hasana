using Hasana.Application.Appreciations;
using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;

// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>
///     A task as an agent's list shows it. <c>Project</c> is null where no readable project page shows it, <c>Section</c> where the task sits in none there, and <c>Part</c> where the
///     list is not My Tasks. <c>Likes</c> and <c>Appreciations</c> are null where they were not read. On My Tasks, <c>Section</c> names one of the person's own sections or Recently assigned.
/// </summary>
public sealed record AgentTaskRow(long Id, string Name, WorkStatus Status, string? StatusName, string? Assignee, DateOnly? DueDate, DateOnly? StartDate, string? Project, string? Section, AgentMyTasksPart? Part, bool IsMilestone = false, AgentLikes? Likes = null)
{
    /// <summary>The Appreciations of the task, in the order they were given.</summary>
    public IReadOnlyList<AgentAppreciation>? Appreciations { get; init; }

    /// <summary>The row of <paramref name="task" />, listed where <paramref name="place" /> says.</summary>
    public static AgentTaskRow From(TaskRow task, AgentTaskPlaceReadout place) =>
        new(task.Id, task.Name, task.Status, task.StatusName, task.Assignee?.Name, task.DueDate, task.StartDate, place.Project, place.Section, place.Part, task.IsMilestone, AgentLikes.From(task.Likes));

    /// <summary>The row of a task a search found.</summary>
    public static AgentTaskRow From(TaskResult task) => From(task, AgentTaskReadout.NONE);

    /// <summary>The row of a task a search found, with what <paramref name="readout" /> read beside it.</summary>
    public static AgentTaskRow From(TaskResult task, AgentTaskReadout readout) =>
        new(task.Id, task.Name, task.Status, task.StatusName, readout.Assignee, readout.DueDate, readout.StartDate, task.ProjectName, readout.Section, Part: null, Likes: AgentLikes.From(readout.Likes));

    /// <summary>The row with the Appreciations <paramref name="given" /> to its task.</summary>
    public AgentTaskRow Appreciated(IEnumerable<GivenAppreciation> given) => this with { Appreciations = given.Select(AgentAppreciation.From).ToList() };
}
