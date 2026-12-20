using Hasana.Application.Filtering;
using Hasana.Application.Search;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>The words that stand for the values of search operators that need no lookup.</summary>
public static class SearchValueText
{
    /// <summary>
    ///     The words for <paramref name="key" />, a value that needs no lookup of <paramref name="searchOperator" />, any operator but <see cref="SearchOperator.Is" />, whose
    ///     words <see cref="IsValue" /> gives.
    /// </summary>
    public static string StaticValue(this IStringLocalizer<Strings> localizer, SearchOperator searchOperator, string key) => searchOperator switch
    {
        SearchOperator.Find => localizer.Name(SearchOperators.FindOf(key)!.Value),
        SearchOperator.Due or SearchOperator.Start or SearchOperator.Finish => localizer.Name(SearchOperators.PeriodOf(key)!.Value),
        SearchOperator.Kind => localizer.Name(SearchOperators.ProjectKindOf(key)!.Value),
        SearchOperator.Status => SearchOperators.StatusValueOf(key) is { } status ? localizer.Name(status) : localizer["SearchValueNoStatus"],
        _ => localizer.Me(SearchOperators.NamedTypeOf(searchOperator)),
    };

    /// <summary>The words for a value of <see cref="SearchOperator.Is" />, by the condition it stands for, such as Open or Blocked.</summary>
    public static string IsValue(this IStringLocalizer<Strings> localizer, FilterCondition condition) => condition.Field switch
    {
        FilterField.Status => localizer[SearchOperators.ValueOf(condition) == SearchOperators.OPEN ? "SearchValueOpen" : "SearchValueDone"],
        FilterField.ProjectCompleted => localizer[condition.IsNo ? "FilterProjectOpen" : "FilterFieldProjectCompleted"],
        _ => localizer.Name(condition.Field),
    };

    /// <summary>The words for <see cref="FilterValues.ME" /> as the value of a field of <paramref name="type" />: the reader, or the reader's teams.</summary>
    public static string Me(this IStringLocalizer<Strings> localizer, FilterValueType? type) => localizer[type == FilterValueType.Team ? "FilterMyTeams" : "FilterMe"];
}
