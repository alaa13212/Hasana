namespace Hasana.Application.Filtering;

/// <summary>What the values of a filter condition are.</summary>
public enum FilterValueType
{
    Words,

    Number,

    /// <summary>A length of time in hours and minutes, as its whole seconds.</summary>
    Duration,

    Date,

    Flag,

    Status,

    ReviewState,

    DueVersusRequested,

    /// <summary>What became of a task's Expected deliverables, by name.</summary>
    ExpectedOutcome,

    /// <summary>A person, or the reader.</summary>
    Person,

    /// <summary>A team, or every team of the reader.</summary>
    Team,

    Project,

    /// <summary>A portfolio, by its id, which only a search opened from a Report names.</summary>
    Portfolio,

    Section,

    Tag,

    /// <summary>A task, by its id.</summary>
    Task,

    /// <summary>A Form, by its id.</summary>
    Form,

    /// <summary>The name of an option of a dropdown Custom field.</summary>
    Option,

    /// <summary>A project's kind, by name.</summary>
    ProjectKind,

    /// <summary>A Status update value, by name.</summary>
    StatusUpdateValue,
}
