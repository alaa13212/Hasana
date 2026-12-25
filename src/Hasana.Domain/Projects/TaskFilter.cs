namespace Hasana.Domain.Projects;

/// <summary>The completion filter: which tasks a project's List, Board, Timeline and Calendar views, the Calendar view of My Tasks and a team's calendar show, by whether they are completed.</summary>
public enum TaskFilter
{
    /// <summary>Only the open tasks.</summary>
    Incomplete,

    /// <summary>Open tasks, and the tasks closed within the completion window.</summary>
    OpenAndRecentlyClosed,

    /// <summary>Only the tasks closed within the completion window.</summary>
    CompletedOnly,

    /// <summary>Every task, open or closed.</summary>
    All,
}
