using System.Web;
using Hasana.Application.Filtering;

namespace Hasana.Application.Search;

/// <summary>Writes a search into a link and reads it back.</summary>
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

    /// <summary>The query parameter that holds the number of a Report whose tasks are listed.</summary>
    public const string REPORT_QUERY = "report";

    /// <summary>The query parameter that holds the link key of the saved search the page shows.</summary>
    public const string SAVED_QUERY = "saved";

    /// <summary>The address of <paramref name="query" />, the parameters that are empty left out but the words.</summary>
    public static string Write(SearchQuery query) => Write(query, null);

    /// <summary>The address that opens the saved search with <paramref name="savedKey" /> in its latest version.</summary>
    public static string WriteSaved(Guid savedKey) => $"{PATH}?{SAVED_QUERY}={savedKey}";

    /// <summary>The address of <paramref name="query" /> as an edit of the saved search with <paramref name="savedKey" />; no saved search when null.</summary>
    public static string Write(SearchQuery query, Guid? savedKey)
    {
        List<string> parts = [$"{TEXT_QUERY}={Uri.EscapeDataString(query.Text)}"];
        if (query.Kind is { } kind)
            parts.Add($"{KIND_QUERY}={kind.ToString().ToLowerInvariant()}");

        if (FilterAddress.Write(query.Where) is { } filter)
            parts.Add($"{FilterAddress.QUERY}={Uri.EscapeDataString(filter)}");

        if (query.Scope is { } scope)
            parts.Add($"{SCOPE_QUERY}={Uri.EscapeDataString(scope.Write())}");

        if (query.Report is { } report)
            parts.Add($"{REPORT_QUERY}={Uri.EscapeDataString(report.Write())}");

        if (savedKey is { } saved)
            parts.Add($"{SAVED_QUERY}={saved}");

        return $"{PATH}?{string.Join('&', parts)}";
    }

    /// <summary>The link key of the saved search the query string of an address names; null for none.</summary>
    public static Guid? ReadSaved(string? queryString) => ReadSavedKey(HttpUtility.ParseQueryString(queryString ?? string.Empty)[SAVED_QUERY]);

    /// <summary>The link key <paramref name="text" />, the value of <see cref="SAVED_QUERY" />, holds; null when it is none.</summary>
    public static Guid? ReadSavedKey(string? text) => Guid.TryParse(text, out Guid key) ? key : null;

    /// <summary>The search the query string of an address holds, with or without its leading question mark; what it names wrongly is left out.</summary>
    public static SearchQuery Read(string? queryString)
    {
        System.Collections.Specialized.NameValueCollection values = HttpUtility.ParseQueryString(queryString ?? string.Empty);
        return SearchQuery.From(new SearchAddressParts(values[TEXT_QUERY], values[FilterAddress.QUERY], values[SCOPE_QUERY], values[KIND_QUERY], values[REPORT_QUERY]));
    }
}
