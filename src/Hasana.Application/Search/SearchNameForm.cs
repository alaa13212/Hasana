using Hasana.Application.Filtering;
using Hasana.Application.Reports;

namespace Hasana.Application.Search;

/// <summary>The filters, scope and number of a Report whose names are asked for.</summary>
public sealed class SearchNameForm
{
    public FilterGroup? Where { get; set; }

    /// <summary>Other filters whose names are asked for with those of <see cref="Where" />, each within the limits of a filter of its own.</summary>
    public List<FilterGroup> MoreFilters { get; set; } = [];

    public SearchScope? Scope { get; set; }

    public ReportCondition? Report { get; set; }
}
