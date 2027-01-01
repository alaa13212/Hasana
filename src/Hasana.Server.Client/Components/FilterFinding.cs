using Hasana.Application.Filtering;

namespace Hasana.Server.Client.Components;

/// <summary>What words typed in the filter menu found: a field, one value of a field, or a whole condition.</summary>
/// <param name="Option">The line that shows it.</param>
/// <param name="Field">The field found, or the one whose value or condition was found.</param>
public sealed record FilterFinding(FilterMenuOption Option, FilterFieldOption Field)
{
    /// <summary>The value found; null for a field or a whole condition.</summary>
    public FilterValueOption? Value { get; init; }

    /// <summary>The condition found; null for a field or a value.</summary>
    public FilterCondition? Condition { get; init; }
}
