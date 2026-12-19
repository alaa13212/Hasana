using Hasana.Domain.Projects;

namespace Hasana.Application.Projects;

/// <summary>What a project's settings page shows of the project, and which of its settings the caller may change.</summary>
/// <param name="CanEdit">Whether the caller works on the owning team's projects, which lets them change the custom fields, tags and visibility.</param>
/// <param name="CanDelete">Whether the caller may delete the project.</param>
public sealed record ProjectSettings(long Id, string Name, long TeamId, string TeamName, ProjectVisibility Visibility, bool CanEdit, bool CanDelete)
{
    /// <summary>The settings of <paramref name="project" />, whose team is loaded, for a caller with <paramref name="rights" />.</summary>
    public static ProjectSettings From(Project project, ProjectRights rights) =>
        new(project.Id, project.Name, project.TeamId, project.Team.Name, project.Visibility, rights.CanEdit, rights.CanDelete);
}
