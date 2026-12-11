using Hasana.Application.Tasks;

namespace Hasana.Application.Projects;

/// <summary>A section of a project's List view with the tasks it shows, in order.</summary>
/// <param name="Id">The section's id; null for the tasks that sit in no section.</param>
/// <param name="Name">The section's name; null for the tasks that sit in no section.</param>
public sealed record ProjectSectionView(long? Id, string? Name, IReadOnlyList<TaskRow> Tasks);
