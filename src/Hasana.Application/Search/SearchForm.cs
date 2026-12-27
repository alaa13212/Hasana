using Hasana.Application.Filtering;
using Hasana.Application.Refusals;
using Hasana.Application.Reports;
using Hasana.Application.Validation;
using Hasana.Domain.SavedSearches;

namespace Hasana.Application.Search;

/// <summary>What a search asks: the words to find, the filter and scope that narrow it and, to see more results of one kind, which kind.</summary>
public sealed class SearchForm
{
    /// <summary>The longest search text a search takes, the same as a saved search holds.</summary>
    public const int MAX_TEXT_LENGTH = SavedSearch.MAX_TEXT_LENGTH;

    /// <summary>How many results of each kind a search shows without a kind named.</summary>
    public const int PREVIEW_COUNT = 5;

    /// <summary>How many results of one kind a search shows when its kind is named.</summary>
    public const int MAX_COUNT = 100;

    [MaxTextLength(Refusal.SearchTooLong, MAX_TEXT_LENGTH)]
    public string Text { get; set; } = string.Empty;

    /// <summary>The filter builder's conditions; when present, only tasks are searched, or only projects for a Projects filter, and <see cref="Text" /> may be empty. A condition still missing its value narrows nothing.</summary>
    public FilterGroup? Where { get; set; }

    /// <summary>The place to limit the search to; when present, only tasks are searched and <see cref="Text" /> may be empty. A scope the searcher may not read finds nothing.</summary>
    public SearchScope? Scope { get; set; }

    /// <summary>The number of a Report whose tasks to list, the longest first; when present, only tasks are searched and <see cref="Text" /> may be empty.</summary>
    public ReportCondition? Report { get; set; }

    /// <summary>Whether to say where each task has a word its name lacks and, when nothing is what the words ask for, to show the nearest tasks, as <see cref="NearMatch" /> says.</summary>
    public bool ShouldGuide { get; set; }

    /// <summary>The kind to show up to <see cref="MAX_COUNT" /> results of; null to show the first few of each kind.</summary>
    public SearchKind? Kind { get; set; }

    /// <summary>How many results of the kind, or of the tasks a filter, a scope or a Report's number finds, to skip, for the page after the first; 0 for the first.</summary>
    public int Offset { get; set; }

    /// <summary>How many results of that kind to show, at most <see cref="MAX_COUNT" />; null for <see cref="MAX_COUNT" />.</summary>
    public int? Count { get; set; }
}
