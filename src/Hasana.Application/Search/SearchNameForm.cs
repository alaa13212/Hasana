using Hasana.Application.Filtering;
using Hasana.Application.Reports;

namespace Hasana.Application.Search;

/// <summary>The filter, scope and number of a Report whose names are asked for.</summary>
public sealed class SearchNameForm
{
    public FilterGroup? Where { get; set; }

    public SearchScope? Scope { get; set; }

    public ReportCondition? Report { get; set; }
}
