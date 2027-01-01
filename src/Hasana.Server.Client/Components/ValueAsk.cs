using Hasana.Application.Filtering;

namespace Hasana.Server.Client.Components;

/// <summary>The values to count the tasks of: those of the field of <paramref name="Condition" /> on <paramref name="Page" />, which for a date field are <paramref name="Dates" />.</summary>
public sealed record ValueAsk(CountedPage Page, FilterCondition Condition, IReadOnlyList<FilterDate> Dates);
