using System.Text.Json.Serialization;
using Hasana.Application.Tasks;
using Hasana.Domain.Extensions;

namespace Hasana.Application.Sections;

/// <summary>A section of a project's tasks or of a task's subtasks, with the ones it shows, in order.</summary>
/// <param name="Id">The section's id; null for those that sit in no section.</param>
/// <param name="Name">The section's name; null for those that sit in no section.</param>
public sealed record SectionView(long? Id, string? Name, IReadOnlyList<TaskRow> Tasks)
{
    /// <summary>No section, without its tasks.</summary>
    public static SectionView None { get; } = new(null, null, []);

    /// <summary>Whether the section is still being added.</summary>
    [JsonIgnore]
    public bool IsBeingAdded => Id < 0;

    /// <summary>A section that is still being added under <paramref name="name" />, told from the others by <paramref name="id" />, which is below zero.</summary>
    public static SectionView BeingAdded(long id, string name) => new(id, name, []);

    /// <summary>The section <paramref name="heading" /> heads, or no section when null, with <paramref name="tasks" />.</summary>
    public static SectionView From(SectionHeading? heading, IReadOnlyList<TaskRow> tasks) => new(heading?.Id, heading?.Name, tasks);

    /// <summary>The section the task sits in in <paramref name="home" />, without its tasks.</summary>
    public static SectionView From(TaskHomeView home) => new(home.SectionId, home.SectionName, []);

    /// <summary>This section with <paramref name="tasks" /> in place of its own.</summary>
    public SectionView Holding(IReadOnlyList<TaskRow> tasks) => this with { Tasks = tasks };

    /// <summary>This section under another <paramref name="name" />.</summary>
    public SectionView Renamed(string name) => this with { Name = name };

    /// <summary>This section with only its open tasks.</summary>
    public SectionView OpenOnly() => this with { Tasks = Tasks.Where(task => !task.Status.IsClosed()).ToList() };

    /// <summary>This section without the tasks with <paramref name="taskIds" />.</summary>
    public SectionView Without(IEnumerable<long> taskIds) => this with { Tasks = Tasks.ExceptBy(taskIds, task => task.Id).ToList() };
}
