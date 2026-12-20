namespace Hasana.Domain.Projects;

/// <summary>Who may read a project and its tasks, or a portfolio.</summary>
public enum ProjectVisibility
{
    /// <summary>Everyone in the workspace.</summary>
    Public,

    /// <summary>Workspace admins, those who work on the owning team's projects, and the project's or portfolio's members.</summary>
    Private,
}
