using Hasana.Application.Tasks;

namespace Hasana.Application.Sections;

/// <summary>A section of a project's tasks or of a task's subtasks, with the ones it shows, in order.</summary>
/// <param name="Id">The section's id; null for those that sit in no section.</param>
/// <param name="Name">The section's name; null for those that sit in no section.</param>
public sealed record SectionView(long? Id, string? Name, IReadOnlyList<TaskRow> Tasks)
{
    /// <summary>No section, without its tasks.</summary>
    public static SectionView None { get; } = new(null, null, []);

    /// <summary>The section <paramref name="section" />, or no section when null, with <paramref name="tasks" />.</summary>
    public static SectionView From(TaskRowsSection? section, IReadOnlyList<TaskRow> tasks) => new(section?.Id, section?.Name, tasks);

    /// <summary>The section the task sits in in <paramref name="home" />, without its tasks.</summary>
    public static SectionView From(TaskHomeView home) => new(home.SectionId, home.SectionName, []);
}
