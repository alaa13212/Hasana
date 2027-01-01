namespace Hasana.Application.Search;

/// <summary>
///     A word typed before a colon in a search that turns the value after it into a filter condition, or, for <see cref="Find" />, picks whether the filter is of tasks or of projects.
///     Each operator stands for a condition of the kind the filter narrows, and one the kind does not have stays in the words.
/// </summary>
public enum SearchOperator
{
    /// <summary>The person the task is assigned to.</summary>
    Assignee,

    /// <summary>The person who asked for the work.</summary>
    Requester,

    /// <summary>A person who follows the task.</summary>
    Follower,

    /// <summary>A person asked to review the task.</summary>
    Reviewer,

    /// <summary>The team the task is assigned to, or the team that owns the project.</summary>
    Team,

    /// <summary>A project that lists the task.</summary>
    Project,

    /// <summary>The section of a project the task sits in.</summary>
    Section,

    /// <summary>A tag the task carries.</summary>
    Tag,

    /// <summary>Whether the task is open, done, Blocked or Blocking, or the project open, done or late.</summary>
    Is,

    /// <summary>The day, period or span of days the task is due.</summary>
    Due,

    /// <summary>The day, period or span of days the task or project starts.</summary>
    Start,

    /// <summary>A task the task is related to.</summary>
    Related,

    /// <summary>A Form that made the task or was filled in on it.</summary>
    Form,

    /// <summary>Whether the search's filter is of tasks or of projects.</summary>
    Find,

    /// <summary>The project's kind.</summary>
    Kind,

    /// <summary>The day, period or span of days of the project's Target finish.</summary>
    Finish,

    /// <summary>The project's status, from its latest Status update, or none.</summary>
    Status,

    /// <summary>The project's Project owner.</summary>
    Owner,
}
