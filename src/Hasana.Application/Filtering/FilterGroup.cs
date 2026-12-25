using System.Text.Json.Serialization;

namespace Hasana.Application.Filtering;

/// <summary>Conditions and nested groups that all have to hold, or any of which has to.</summary>
public sealed class FilterGroup
{
    /// <summary>What the filter narrows, read on the outermost group only; every condition in it is of that kind.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public FilterOf Of { get; set; }

    /// <summary>Whether one holding is enough (OR) instead of all having to (AND).</summary>
    public bool IsAny { get; set; }

    public List<FilterCondition> Conditions { get; set; } = new();

    public List<FilterGroup> Groups { get; set; } = new();

    /// <summary>Whether the filter holds no condition and no group.</summary>
    [JsonIgnore]
    public bool IsEmpty => Conditions.Count == 0 && Groups.Count == 0;

    /// <summary>A filter like this one that can be changed on its own.</summary>
    public FilterGroup Copy() => new() { Of = Of, IsAny = IsAny, Conditions = Conditions.Select(condition => condition.Copy()).ToList(), Groups = Groups.Select(inner => inner.Copy()).ToList() };

    /// <summary>A filter like this one that names no Template role.</summary>
    public FilterGroup WithoutRoles()
    {
        FilterGroup copy = Copy();
        foreach (FilterCondition condition in copy.AllConditions())
            condition.Values.RemoveAll(value => FilterValues.RoleIdOf(value) is not null);

        return copy;
    }

    /// <summary>A filter of the same kind in which this one and <paramref name="more" /> all have to hold.</summary>
    public FilterGroup With(IReadOnlyList<FilterCondition> more)
    {
        bool isMixed = IsAny && Conditions.Count + Groups.Count > 1;
        return isMixed ? new FilterGroup { Of = Of, Conditions = [.. more], Groups = [this] } : new FilterGroup { Of = Of, Conditions = [.. Conditions, .. more], Groups = Groups };
    }

    /// <summary>A filter of the same kind with the condition at <paramref name="index" /> of the outermost group taken out.</summary>
    public FilterGroup Without(int index) => new() { Of = Of, IsAny = IsAny, Conditions = Conditions.Where((_, at) => at != index).ToList(), Groups = Groups };

    /// <summary>The conditions of the group and of the groups in it, at any depth.</summary>
    public IEnumerable<FilterCondition> AllConditions() => Conditions.Concat(Groups.SelectMany(inner => inner.AllConditions()));

    /// <summary>The distinct ids the conditions of the group and of the groups in it name of one <paramref name="type" /> of thing.</summary>
    public List<long> NamedIds(FilterValueType type) => AllConditions()
        .Where(condition => condition.Field != FilterField.CustomField && FilterFields.ShapeOf(condition).ValueType == type)
        .SelectMany(condition => condition.NamedIds())
        .Distinct()
        .ToList();
}
