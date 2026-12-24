using Hasana.Domain.Reports;

namespace Hasana.Infrastructure.Reports;

/// <summary>Remembers which Reports the caller opened.</summary>
internal interface IOpenedReports
{
    /// <summary>Remembers that the caller opened the Report of <paramref name="subject" /> now; a database that fails or does not answer soon is logged and nothing is remembered.</summary>
    Task RememberAsync(ReportSubject subject, CancellationToken cancellationToken);
}
