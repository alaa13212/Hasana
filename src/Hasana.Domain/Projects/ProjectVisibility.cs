namespace Hasana.Domain.Projects;

/// <summary>Who may read a project and its tasks.</summary>
public enum ProjectVisibility
{
    /// <summary>Everyone in the workspace.</summary>
    Public,

    /// <summary>Workspace admins, those who work on the owning team's projects, and the project's members.</summary>
    Private,
}
