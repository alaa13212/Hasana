namespace Hasana.Application.Search;

/// <summary>The words of a value, typed after an operator or shown in a filter, that no field, period, kind or other list of choices names.</summary>
public enum SearchValue
{
    /// <summary>Tasks still open.</summary>
    Open,

    /// <summary>Tasks that are done.</summary>
    Done,

    /// <summary>Projects not completed.</summary>
    OpenProject,

    /// <summary>Projects without a status.</summary>
    NoStatus,

    /// <summary>Without a person, such as an assignee.</summary>
    Nobody,

    /// <summary>Without a team.</summary>
    NoTeam,

    /// <summary>In no project.</summary>
    NoProject,

    /// <summary>In no section.</summary>
    NoSection,

    /// <summary>Without a tag.</summary>
    NoTag,

    /// <summary>Related to no task.</summary>
    NoTask,

    /// <summary>Made by no Form and filled in on none.</summary>
    NoForm,

    /// <summary>Without an answer in a Custom field.</summary>
    NoValue,

    /// <summary>The reader.</summary>
    Me,

    /// <summary>Every team of the reader.</summary>
    MyTeams,
}
