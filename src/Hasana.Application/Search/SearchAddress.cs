using System.Web;
using Hasana.Application.Filtering;

namespace Hasana.Application.Search;

/// <summary>Writes a search into a link and reads it back; the format a saved search and an agent's search will keep.</summary>
public static class SearchAddress
{
    /// <summary>The path of the search page.</summary>
    public const string PATH = "/search";

    /// <summary>The query parameter that holds the words.</summary>
    public const string TEXT_QUERY = "q";

    /// <summary>The query parameter that holds the kind to show most results of.</summary>
    public const string KIND_QUERY = "kind";

    /// <summary>The query parameter that holds the scope, such as <c>project:12</c>.</summary>
    public const string SCOPE_QUERY = "scope";

    /// <summary>The address of <paramref name="query" />, the parameters that are empty left out but the words.</summary>
    public static string Write(SearchQuery query)
    {
        List<string> parts = [$"{TEXT_QUERY}={Uri.EscapeDataString(query.Text)}"];
        if (query.Kind is { } kind)
            parts.Add($"{KIND_QUERY}={kind.ToString().ToLowerInvariant()}");

        if (FilterAddress.Write(query.Where) is { } filter)
            parts.Add($"{FilterAddress.QUERY}={Uri.EscapeDataString(filter)}");

        if (query.Scope is { } scope)
            parts.Add($"{SCOPE_QUERY}={Uri.EscapeDataString(scope.Write())}");

        return $"{PATH}?{string.Join('&', parts)}";
    }

    /// <summary>The search the query string of an address holds, with or without its leading question mark; what it names wrongly is left out.</summary>
    public static SearchQuery Read(string? queryString)
    {
        System.Collections.Specialized.NameValueCollection values = HttpUtility.ParseQueryString(queryString ?? string.Empty);
        SearchKind? kind = Enum.TryParse(values[KIND_QUERY], true, out SearchKind parsed) && Enum.IsDefined(parsed) ? parsed : null;
        return new SearchQuery(values[TEXT_QUERY] ?? string.Empty, FilterAddress.Read(values[FilterAddress.QUERY]), SearchScope.Read(values[SCOPE_QUERY]), kind);
    }
}
