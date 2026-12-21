namespace Hasana.Application.Filtering;

/// <summary>The kind of answer a filter field takes, which says what it can be compared with.</summary>
public enum FilterFieldKind
{
    /// <summary>Words.</summary>
    Text,

    /// <summary>A number.</summary>
    Number,

    /// <summary>A date.</summary>
    Date,

    /// <summary>Some of a list of choices, which a task or project may have none of.</summary>
    Choice,

    /// <summary>One of a list of choices that every task or project has or lacks by itself.</summary>
    Fixed,

    /// <summary>Yes or no.</summary>
    Flag,
}
