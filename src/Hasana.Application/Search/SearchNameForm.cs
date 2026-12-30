using Hasana.Application.Filtering;
using Hasana.Application.Refusals;
using Hasana.Application.Reports;
using Hasana.Application.Validation;
using Hasana.Domain.Rules;

namespace Hasana.Application.Search;

/// <summary>The filters, scope and number of a Report whose names are asked for.</summary>
public sealed class SearchNameForm
{
    public FilterGroup? Where { get; set; }

    /// <summary>Other filters whose names are asked for with those of <see cref="Where" />, each within the limits of a filter of its own: at most those of a Rule with every Branch it can have.</summary>
    [MaxCount(Refusal.InvalidFilter, RuleBranches.MAX_IN_RULE + 1)]
    public List<FilterGroup> MoreFilters { get; set; } = [];

    public SearchScope? Scope { get; set; }

    public ReportCondition? Report { get; set; }
}
