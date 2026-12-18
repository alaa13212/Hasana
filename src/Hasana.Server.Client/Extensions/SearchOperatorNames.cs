using Hasana.Application.Search;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>The names a person may type for each search operator in the interface's language.</summary>
public static class SearchOperatorNames
{
    /// <summary>The operators by name: the English names, which always work, and those of the interface's language.</summary>
    public static IReadOnlyDictionary<string, SearchOperator> Of(IStringLocalizer<Strings> localizer) =>
        SearchOperators.NamesWith(SearchOperators.All.Select(searchOperator => new KeyValuePair<string, SearchOperator>(localizer.Name(searchOperator), searchOperator)));
}
