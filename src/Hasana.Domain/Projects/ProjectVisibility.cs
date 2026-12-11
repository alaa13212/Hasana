namespace Hasana.Domain.Projects;

/// <summary>Who may read a project and its tasks.</summary>
public enum ProjectVisibility
{
    /// <summary>Everyone in the workspace.</summary>
    Workspace,

    /// <summary>Only those who work on the owning team's projects.</summary>
    Private,
}
