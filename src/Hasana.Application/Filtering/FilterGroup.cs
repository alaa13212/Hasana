namespace Hasana.Application.Filtering;

/// <summary>Conditions and nested groups that all have to hold, or any of which has to.</summary>
public sealed class FilterGroup
{
    /// <summary>Whether one holding is enough (OR) instead of all having to (AND).</summary>
    public bool IsAny { get; set; }

    public List<FilterCondition> Conditions { get; set; } = new();

    public List<FilterGroup> Groups { get; set; } = new();
}
