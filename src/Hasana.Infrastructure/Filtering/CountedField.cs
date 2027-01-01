using Hasana.Application.Filtering;

namespace Hasana.Infrastructure.Filtering;

/// <summary>A field whose values are counted, named by a condition on it, and what the page of one project reads it against.</summary>
internal sealed record CountedField(FilterCondition On, FilterRun Run)
{
    /// <summary>What the field takes.</summary>
    public FilterFieldShape Shape => FilterFields.ShapeOf(On);

    /// <summary>A condition on the field that asks for what <paramref name="ask" /> puts in it.</summary>
    public FilterCondition Asked(Action<FilterCondition> ask)
    {
        FilterCondition condition = new() { Field = On.Field, CustomName = On.CustomName, CustomKind = On.CustomKind, Operator = FilterOperator.Is };
        ask(condition);
        return condition;
    }
}
