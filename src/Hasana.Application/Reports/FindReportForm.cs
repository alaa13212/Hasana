using Hasana.Application.Refusals;
using Hasana.Application.Search;
using Hasana.Application.Validation;

namespace Hasana.Application.Reports;

/// <summary>The words a person looks for a Report by.</summary>
public sealed class FindReportForm
{
    /// <summary>The most Reports an answer holds.</summary>
    public const int MAX_COUNT = 20;

    [MaxTextLength(Refusal.SearchTooLong, SearchForm.MAX_TEXT_LENGTH)]
    public string Text { get; set; } = string.Empty;
}
