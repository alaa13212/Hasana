using Hasana.Application.Refusals;
using Hasana.RemoteService;
using Microsoft.AspNetCore.Authorization;

namespace Hasana.Application.Reports;

/// <summary>The Reports a person may open.</summary>
[RemoteService]
public interface IReportListService
{
    /// <summary>The Reports the Reports page lists for the caller, only those they may open now.</summary>
    [Authorize]
    Task<ReportList> GetAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     At most <see cref="FindReportForm.MAX_COUNT" /> teams, projects and portfolios whose name has every typed word a search looks for and whose Report the caller may open,
    ///     by name; refuses with <see cref="Refusal.SearchTooLong" />.
    /// </summary>
    [Authorize]
    Task<IReadOnlyList<ReportLink>> FindAsync(FindReportForm form, CancellationToken cancellationToken);
}
