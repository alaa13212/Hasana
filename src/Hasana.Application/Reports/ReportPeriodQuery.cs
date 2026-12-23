using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.Reports;

/// <summary>What days a Report is opened on.</summary>
public sealed class ReportPeriodQuery
{
    /// <summary>The most days one Report covers.</summary>
    public const int MAX_DAYS = 3660;

    [DefinedValue(Refusal.InvalidReportPeriod)]
    public ReportPeriod Period { get; set; }

    /// <summary>The first day of the reader's own dates; unread for any other period.</summary>
    public DateOnly? From { get; set; }

    /// <summary>The last day of the reader's own dates; unread for any other period.</summary>
    public DateOnly? To { get; set; }
}
