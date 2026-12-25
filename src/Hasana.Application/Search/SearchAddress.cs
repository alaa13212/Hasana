using System.Globalization;
using System.Web;
using Hasana.Application.Filtering;
using Hasana.Application.Reports;
using Hasana.Domain.Extensions;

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

    /// <summary>The query parameter that holds the id of the saved search the page shows.</summary>
    public const string SAVED_QUERY = "saved";

    /// <summary>The address of <paramref name="query" />, the parameters that are empty left out but the words.</summary>
    public static string Write(SearchQuery query) => Write(query, null);

    /// <summary>The address that opens the saved search with <paramref name="savedId" /> in its latest version.</summary>
    public static string WriteSaved(long savedId) => $"{PATH}?{SAVED_QUERY}={savedId}";

    /// <summary>The address of <paramref name="query" /> as an edit of the saved search with <paramref name="savedId" />; no saved search when null.</summary>
    public static string Write(SearchQuery query, long? savedId)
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

        if (savedId is { } saved)
            parts.Add($"{SAVED_QUERY}={saved}");

        return $"{PATH}?{string.Join('&', parts)}";
    }

    /// <summary>The id of the saved search the query string of an address names; null for none.</summary>
    public static long? ReadSaved(string? queryString) =>
        long.TryParse(HttpUtility.ParseQueryString(queryString ?? string.Empty)[SAVED_QUERY], NumberStyles.None, CultureInfo.InvariantCulture, out long id) ? id : null;

    /// <summary>The search the query string of an address holds, with or without its leading question mark; what it names wrongly is left out.</summary>
    public static SearchQuery Read(string? queryString)
    {
        System.Collections.Specialized.NameValueCollection values = HttpUtility.ParseQueryString(queryString ?? string.Empty);
        return Read(new SearchAddressParts(values[TEXT_QUERY], values[FilterAddress.QUERY], values[SCOPE_QUERY], values[KIND_QUERY], values[REPORT_QUERY]));
    }

    /// <summary>
    ///     The search the parameters of an address hold; what they name wrongly is left out. The operators typed in the words, such as <c>assignee:me</c>,
    ///     become conditions of the filter, and a value that names nobody stays in the words. A filter of projects drops the scope and the
    ///     number of a Report.
    /// </summary>
    public static SearchQuery Read(SearchAddressParts parts)
    {
        FilterGroup? filter = FilterAddress.Read(parts.Filter);
        SearchTyped typed = TypedConditions.For(filter?.Of ?? FilterOf.Tasks).Extract(parts.Text ?? string.Empty, SearchOperators.EnglishNames);
        FilterGroup? where = typed.Within(filter);
        SearchScope? scope = where?.Of == FilterOf.Projects ? null : SearchScope.Read(parts.Scope);
        ReportCondition? report = where?.Of == FilterOf.Projects ? null : ReportCondition.Read(parts.Report);
        return new SearchQuery(typed.Words, where, scope, EnumParser.ReadDefined<SearchKind>(parts.Kind), report);
    }
}
