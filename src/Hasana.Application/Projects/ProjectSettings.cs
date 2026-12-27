using Hasana.Domain.Projects;
using Hasana.Domain.Visibility;

namespace Hasana.Application.Projects;

/// <summary>What a project's settings page shows of the project, and which of its settings the caller may change.</summary>
/// <param name="CanEdit">Whether the caller works on the owning team's projects, which lets them change the custom fields, tags, visibility and Shift mode.</param>
/// <param name="CanDelete">Whether the caller may delete the project.</param>
public sealed record ProjectSettings(long Id, string Name, long TeamId, string TeamName, ItemVisibility Visibility, bool CanEdit, bool CanDelete)
{
    /// <summary>How the project's tasks move when a task they wait on moves later.</summary>
    public ShiftMode ShiftMode { get; init; }

    /// <summary>The settings with another visibility.</summary>
    public ProjectSettings With(ItemVisibility visibility) => this with { Visibility = visibility };

    /// <summary>The settings with another Shift mode.</summary>
    public ProjectSettings With(ShiftMode mode) => this with { ShiftMode = mode };

    /// <summary>The settings of <paramref name="project" />, whose team is loaded, for a caller with <paramref name="rights" />.</summary>
    public static ProjectSettings From(Project project, ProjectRights rights) =>
        new(project.Id, project.Name, project.TeamId, project.Team.Name, project.Visibility, rights.CanEdit, rights.CanDelete) { ShiftMode = project.ShiftMode };
}
