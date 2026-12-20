using Hasana.Domain.Projects;

namespace Hasana.Application.Projects;

/// <summary>A project in the workspace, as a list of projects shows it, with whether the caller pinned it to their side navigation.</summary>
public sealed record ProjectSummary(long Id, string Name, ProjectKind Kind, ProjectVisibility Visibility, long TeamId, string TeamName, bool IsPinned = false)
{
    /// <summary>Whether the project is completed.</summary>
    public bool IsCompleted { get; init; }

    /// <summary>
    ///     Whether the project is archived, which keeps it out of the side navigation, the default project list, the team page's project list and project pickers,
    ///     the filter builder's and the mention picker's among them.
    /// </summary>
    public bool IsArchived { get; init; }

    /// <summary>The summary of <paramref name="project" />, whose team is loaded.</summary>
    public static ProjectSummary From(Project project, bool isPinned) =>
        new(project.Id, project.Name, project.Kind, project.Visibility, project.TeamId, project.Team.Name, isPinned) { IsCompleted = project.IsCompleted, IsArchived = project.IsArchived };
}
