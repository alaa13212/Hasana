namespace Hasana.Application.Search;

/// <summary>A word typed before a colon in a search that turns the value after it into a filter condition.</summary>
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

    /// <summary>The team the task is assigned to.</summary>
    Team,

    /// <summary>A project that lists the task.</summary>
    Project,

    /// <summary>The section of a project the task sits in.</summary>
    Section,

    /// <summary>A tag the task carries.</summary>
    Tag,

    /// <summary>Whether the task is open, done, Blocked or Blocking.</summary>
    Is,

    /// <summary>The day or period the task is due.</summary>
    Due,

    /// <summary>The day or period the task starts.</summary>
    Start,

    /// <summary>A task the task is related to.</summary>
    Related,
}
