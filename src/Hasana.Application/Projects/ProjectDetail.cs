using Hasana.Domain.Projects;

namespace Hasana.Application.Projects;

/// <summary>A project's List view: the tasks its filter shows in the tasks-in-no-section group then each section, and whether the caller may change it.</summary>
/// <param name="CanEdit">Whether the caller works on the owning team's projects.</param>
public sealed record ProjectDetail(
    long Id,
    string Name,
    ProjectKind Kind,
    ProjectVisibility Visibility,
    long TeamId,
    string TeamName,
    bool CanEdit,
    TaskFilter Filter,
    IReadOnlyList<ProjectSectionView> Sections);
