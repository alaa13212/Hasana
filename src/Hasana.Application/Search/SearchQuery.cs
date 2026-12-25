using Hasana.Application.Filtering;
using Hasana.Application.Reports;
using Hasana.Application.SavedSearches;
using Hasana.Domain.Extensions;
using Hasana.Domain.SavedSearches;

namespace Hasana.Application.Search;

/// <summary>A search as its link holds it: the words, the filter, the place it is limited to, the number of a Report whose tasks it lists and the kind it shows most results of.</summary>
public sealed record SearchQuery(string Text, FilterGroup? Where = null, SearchScope? Scope = null, SearchKind? Kind = null, ReportCondition? Report = null)
{
    /// <summary>A search for nothing.</summary>
    public static readonly SearchQuery EMPTY = new(string.Empty);

    /// <summary>Whether the search lists projects only: its filter is of projects.</summary>
    public bool IsProjectsOnly => Where?.Of == FilterOf.Projects;

    /// <summary>Whether the search lists tasks only: it has a filter of tasks, a scope or a number of a Report.</summary>
    public bool IsTasksOnly => !IsProjectsOnly && (Where is not null || Scope is not null || Report is not null);

    /// <summary>Whether the search has words, a filter, a scope or a number of a Report to search by.</summary>
    public bool IsSearchable => !string.IsNullOrWhiteSpace(Text) || IsTasksOnly || IsProjectsOnly;

    /// <summary>What the search's filter narrows.</summary>
    public FilterOf Of => Where?.Of ?? FilterOf.Tasks;

    /// <summary>A search for <paramref name="words" /> alone.</summary>
    public static SearchQuery ByWords(string words) => new(words);

    /// <summary>A search by <paramref name="where" /> alone.</summary>
    public static SearchQuery ByFilter(FilterGroup where) => new(string.Empty, where);

    /// <summary>A search for the tasks behind <paramref name="number" /> of a Report.</summary>
    public static SearchQuery ByReport(ReportCondition number) => new(string.Empty, Report: number);

    /// <summary>The search <paramref name="search" /> saves, showing the first few results of each kind.</summary>
    public static SearchQuery From(SavedSearch search) =>
        new(search.Text, FilterAddress.Read(search.FilterText), SearchScope.Read(search.ScopeText), Report: ReportCondition.Read(search.ReportText));

    /// <summary>The search <paramref name="content" /> holds, showing the first few results of each kind.</summary>
    public static SearchQuery From(SavedSearchContent content) => new(content.Text, content.Where, content.Scope, Report: content.Report);

    /// <summary>
    ///     The search the parameters of an address hold; what they name wrongly is left out. The operators typed in the words, such as <c>assignee:me</c>,
    ///     become conditions of the filter, and a value that names nobody stays in the words. A filter of projects drops the scope and the
    ///     number of a Report.
    /// </summary>
    public static SearchQuery From(SearchAddressParts parts)
    {
        FilterGroup? filter = FilterAddress.Read(parts.Filter);
        SearchTyped typed = TypedConditions.For(filter?.Of ?? FilterOf.Tasks).Extract(parts.Text ?? string.Empty, SearchOperators.EnglishNames);
        return new SearchQuery(typed.Words, typed.Within(filter), SearchScope.Read(parts.Scope), EnumParser.ReadDefined<SearchKind>(parts.Kind), ReportCondition.Read(parts.Report)).Fitted();
    }

    /// <summary>This search for <paramref name="words" />.</summary>
    public SearchQuery WithWords(string words) => this with { Text = words };

    /// <summary>This search by <paramref name="where" />; null for no filter.</summary>
    public SearchQuery WithFilter(FilterGroup? where) => this with { Where = where };

    /// <summary>This search limited to <paramref name="scope" />; null for the whole workspace.</summary>
    public SearchQuery In(SearchScope? scope) => this with { Scope = scope };

    /// <summary>This search showing most results of <paramref name="kind" />; null for the first few of each.</summary>
    public SearchQuery OfKind(SearchKind? kind) => this with { Kind = kind };

    /// <summary>This search of all tasks, not those behind a number of a Report.</summary>
    public SearchQuery WithoutReport() => this with { Report = null };

    /// <summary>This search, without its scope and the number of a Report when it lists projects.</summary>
    public SearchQuery Fitted() => IsProjectsOnly ? this with { Scope = null, Report = null } : this;

    /// <summary>The form that runs this search.</summary>
    public SearchForm ToForm() => new() { Text = Text, Where = Where, Scope = Scope, Kind = Kind, Report = Report };
}
