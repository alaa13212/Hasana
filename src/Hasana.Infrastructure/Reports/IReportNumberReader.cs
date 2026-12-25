using Hasana.Application.Refusals;
using Hasana.Application.Reports;

namespace Hasana.Infrastructure.Reports;

/// <summary>Reads the tasks behind a number of a Report.</summary>
internal interface IReportNumberReader
{
    /// <summary>
    ///     The tasks <paramref name="condition" /> counts in the caller's reading of the Report; refuses as <see cref="IReportReader.OpenAsync" /> does, with
    ///     <see cref="Refusal.InvalidReportPeriod" />, and with <see cref="Refusal.ReportNumberNotShown" /> when the Report shows them no such row, reviewer or number.
    /// </summary>
    Task<ReportNumberReading> ReadAsync(ReportCondition condition, CancellationToken cancellationToken);
}
