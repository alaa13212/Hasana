namespace Hasana.Application.Filtering;

/// <summary>Conditions and nested groups that all have to hold, or any of which has to.</summary>
public sealed class FilterGroup
{
    /// <summary>Whether one holding is enough (OR) instead of all having to (AND).</summary>
    public bool IsAny { get; set; }

    public List<FilterCondition> Conditions { get; set; } = new();

    public List<FilterGroup> Groups { get; set; } = new();

    /// <summary>A filter in which this one and <paramref name="more" /> all have to hold.</summary>
    public FilterGroup With(IReadOnlyList<FilterCondition> more)
    {
        bool isMixed = IsAny && Conditions.Count + Groups.Count > 1;
        return isMixed ? new FilterGroup { Conditions = [.. more], Groups = [this] } : new FilterGroup { Conditions = [.. Conditions, .. more], Groups = Groups };
    }

    /// <summary>The conditions of the group and of the groups in it, at any depth.</summary>
    public IEnumerable<FilterCondition> AllConditions() => Conditions.Concat(Groups.SelectMany(inner => inner.AllConditions()));

    /// <summary>The distinct ids the conditions of the group and of the groups in it name of one <paramref name="type" /> of thing.</summary>
    public List<long> NamedIds(FilterValueType type) => AllConditions()
        .Where(condition => condition.Field != FilterField.CustomField && FilterFields.ShapeOf(condition).ValueType == type)
        .SelectMany(condition => condition.NamedIds())
        .Distinct()
        .ToList();
}
