using Hasana.Application.Filtering;
using Hasana.Application.Refusals;
using Hasana.Application.Reports;
using Hasana.Application.Search;
using Hasana.Application.Validation;

namespace Hasana.Application.SavedSearches;

/// <summary>What a saved search holds: the words, the filter, the scope and the number of a Report of a search.</summary>
public sealed class SavedSearchContent
{
    [MaxTextLength(Refusal.SearchTooLong, SearchForm.MAX_TEXT_LENGTH)]
    public string Text { get; set; } = string.Empty;

    public FilterGroup? Where { get; set; }

    public SearchScope? Scope { get; set; }

    public ReportCondition? Report { get; set; }

    /// <summary>The content that holds the words, filter, scope and number of a Report of <paramref name="query" />.</summary>
    public static SavedSearchContent From(SearchQuery query) => new() { Text = query.Text, Where = query.Where, Scope = query.Scope, Report = query.Report };

    /// <summary>The search this content holds, showing the first few results of each kind.</summary>
    public SearchQuery ToQuery() => new(Text, Where, Scope, Report: Report);
}
