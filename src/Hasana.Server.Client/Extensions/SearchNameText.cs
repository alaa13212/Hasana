using Hasana.Application.Filtering;
using Hasana.Application.Search;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>What the things a search points at are called.</summary>
public static class SearchNameText
{
    /// <summary>What <paramref name="names" />, null while they are asked for, call a thing of a type with an id, with words for one that is private or gone.</summary>
    public static Func<FilterValueType, long, string> NamesIn(this IStringLocalizer<Strings> localizer, SearchNames? names) => (type, id) =>
        names is null
            ? ConditionNaming.NAME_NOT_READ_YET
            : names.NameOf(type, id) ?? localizer[type is FilterValueType.Project or FilterValueType.Portfolio or FilterValueType.Form ? "SearchPrivate" : "FilterUnavailable"];
}
