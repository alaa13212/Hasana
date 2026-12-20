using Hasana.Application.Sections;
using Hasana.Domain.Projects;

namespace Hasana.Application.Projects;

/// <summary>A project's List or Board view: the tasks its completion filter shows, no-section group first, the window it used, and whether the caller pinned it.</summary>
/// <param name="CanEdit">Whether the caller works on the owning team's projects.</param>
/// <param name="Since">The date completed work counted from; null when <paramref name="WindowDays" /> back from now was used.</param>
public sealed record ProjectDetail(
    long Id,
    string Name,
    ProjectKind Kind,
    ProjectVisibility Visibility,
    long TeamId,
    string TeamName,
    bool CanEdit,
    TaskFilter Filter,
    int WindowDays,
    DateOnly? Since,
    IReadOnlyList<SectionView> Sections,
    bool IsPinned = false,
    TaskSort Sort = TaskSort.Position,
    bool IsSortDescending = false)
{
    /// <summary>Whether the project is completed.</summary>
    public bool IsCompleted { get; init; }

    /// <summary>Whether the project is archived.</summary>
    public bool IsArchived { get; init; }
}
