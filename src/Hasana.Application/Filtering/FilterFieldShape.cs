namespace Hasana.Application.Filtering;

/// <summary>What a filter field takes: how its answer is compared and what its values are.</summary>
public readonly record struct FilterFieldShape(FilterFieldKind Kind, FilterValueType ValueType);
