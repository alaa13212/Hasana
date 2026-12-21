using Hasana.Application.Filtering;

namespace Hasana.Application.Search;

/// <summary>
///     A value typed after an operator that needs no lookup: how it is typed, such as <c>on-track</c>, the enum value whose words show it, and the condition it stands for;
///     null for the values of <see cref="SearchOperator.Find" />, which switch the kind of filter.
/// </summary>
public sealed record TypedValue(string Text, Enum Words, Func<FilterCondition>? Condition);
