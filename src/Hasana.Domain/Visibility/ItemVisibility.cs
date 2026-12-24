namespace Hasana.Domain.Visibility;

/// <summary>Who may read an item that is Public or Private: a project with its tasks, a portfolio or a goal.</summary>
public enum ItemVisibility
{
    /// <summary>Everyone in the workspace.</summary>
    Public,

    /// <summary>Workspace admins, those who work on the owning team's projects, and the item's members; of a goal also its owner and, for an Organisation goal, the leads of teams with none above.</summary>
    Private,
}
