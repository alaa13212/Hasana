namespace Hasana.Domain.Visibility;

/// <summary>Who may read an item that is Public or Private: a project with its tasks, or a portfolio.</summary>
public enum ItemVisibility
{
    /// <summary>Everyone in the workspace.</summary>
    Public,

    /// <summary>Workspace admins, those who work on the owning team's projects, and the project's or portfolio's members.</summary>
    Private,
}
