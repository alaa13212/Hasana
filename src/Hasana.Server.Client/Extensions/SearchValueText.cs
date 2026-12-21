using Hasana.Application.Filtering;
using Hasana.Application.Search;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>The words that stand for the values of search operators that need no lookup.</summary>
public static class SearchValueText
{
    /// <summary>The words for <paramref name="value" />, such as Open, Blocked, This week or On track.</summary>
    public static string Words(this IStringLocalizer<Strings> localizer, TypedValue value) => localizer[value.Words.GetType().Name + value.Words];

    /// <summary>The words for <see cref="FilterValues.ME" /> as the value of a field of <paramref name="type" />: the reader, or the reader's teams.</summary>
    public static string Me(this IStringLocalizer<Strings> localizer, FilterValueType? type) => localizer.Name(type == FilterValueType.Team ? SearchValue.MyTeams : SearchValue.Me);
}
