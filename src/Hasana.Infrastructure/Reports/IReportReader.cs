using Hasana.Application.Refusals;
using Hasana.Application.Reports;
using Hasana.Domain.Reports;

namespace Hasana.Infrastructure.Reports;

/// <summary>Opens the Reports the caller may see and reads what they count.</summary>
internal interface IReportReader
{
    /// <summary>The days <paramref name="query" /> asks for; refuses with <see cref="Refusal.InvalidReportPeriod" />.</summary>
    Task<ReportWindow> ReadWindowAsync(ReportQuery query, CancellationToken cancellationToken);

    /// <summary>What the caller's own Report covers.</summary>
    ReportedWork OpenMine();

    /// <summary>
    ///     What the Report of <paramref name="subject" /> covers; refuses with <see cref="Refusal.ReportNotAllowed" /> for a team whose Report the caller may not see and with
    ///     <see cref="Refusal.UnknownProject" /> or <see cref="Refusal.UnknownPortfolio" /> for a project or portfolio they may not read.
    /// </summary>
    Task<ReportedWork> OpenAsync(ReportSubject subject, CancellationToken cancellationToken);

    /// <summary>The tasks of <paramref name="work" /> completed, and its reviews and decisions asked, in <paramref name="span" />.</summary>
    Task<ReportReading> ReadAsync(ReportedWork work, ReportSpan span, CancellationToken cancellationToken);
}
