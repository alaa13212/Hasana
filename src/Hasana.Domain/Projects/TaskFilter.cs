namespace Hasana.Domain.Projects;

/// <summary>Which of a project's tasks its List view shows.</summary>
public enum TaskFilter
{
    /// <summary>Every task, open or closed.</summary>
    All,

    /// <summary>Open tasks, and the tasks closed within the Backlog completion window.</summary>
    OpenAndRecentlyClosed,
}
