using Hasana.Application.Filtering;

namespace Hasana.Server.Client.Components;

/// <summary>One line of the filter menu: a field to go on with, or a whole condition to add at once.</summary>
public sealed record FilterMenuItem(FilterCondition Condition, bool IsWhole)
{
    /// <summary>What tells the line from the others.</summary>
    public required string Key { get; init; }

    /// <summary>The words the line shows.</summary>
    public required string Text { get; init; }

    /// <summary>Where the line stands and its icon.</summary>
    public required FilterFieldLook Look { get; init; }

    /// <summary>The condition the line starts or adds, with a value of its own.</summary>
    public FilterCondition ToCondition() => Condition.Copy();
}
