namespace Hasana.Application.Search;

/// <summary>The kind of place a search can be limited to.</summary>
public enum SearchScopeKind
{
    /// <summary>The tasks with a Home in a project, subtasks included.</summary>
    Project,

    /// <summary>The tasks assigned to a team or a team below it.</summary>
    Team,

    /// <summary>The tasks waiting in a team's Intake, or the Intake of a team below it.</summary>
    Intake,
}
