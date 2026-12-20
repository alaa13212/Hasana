using Hasana.Application.Filtering;
using Hasana.Application.Search;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>The words that stand for the values of search operators that need no lookup.</summary>
public static class SearchValueText
{
    private static readonly Dictionary<string, string> IS_TEXT_KEYS = new()
    {
        [SearchOperators.OPEN] = "SearchValueOpen",
        [SearchOperators.DONE] = "SearchValueDone",
        [SearchOperators.BLOCKED] = "FilterFieldBlocked",
        [SearchOperators.BLOCKING] = "FilterFieldBlocking",
        [SearchOperators.MILESTONE] = "FilterFieldMilestone",
    };

    /// <summary>The words for <paramref name="key" />, one of <see cref="SearchOperators.StaticValuesOf" /> of <paramref name="searchOperator" />.</summary>
    public static string StaticValue(this IStringLocalizer<Strings> localizer, SearchOperator searchOperator, string key) => searchOperator switch
    {
        SearchOperator.Is => localizer[IS_TEXT_KEYS[key]],
        SearchOperator.Due or SearchOperator.Start => localizer.Name(SearchOperators.PeriodOf(key)!.Value),
        _ => localizer.Me(SearchOperators.NamedTypeOf(searchOperator)),
    };

    /// <summary>The words for <see cref="FilterValues.ME" /> as the value of a field of <paramref name="type" />: the reader, or the reader's teams.</summary>
    public static string Me(this IStringLocalizer<Strings> localizer, FilterValueType? type) => localizer[type == FilterValueType.Team ? "FilterMyTeams" : "FilterMe"];
}
