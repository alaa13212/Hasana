using Hasana.Application.Tasks;

namespace Hasana.Application.Sections;

/// <summary>A section of a project's tasks or of a task's subtasks, with the ones it shows, in order.</summary>
/// <param name="Id">The section's id; null for those that sit in no section.</param>
/// <param name="Name">The section's name; null for those that sit in no section.</param>
public sealed record SectionView(long? Id, string? Name, IReadOnlyList<TaskRow> Tasks);
