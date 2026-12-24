using Hasana.Application.Refusals;
using Hasana.RemoteService;
using Microsoft.AspNetCore.Authorization;

namespace Hasana.Application.Reports;

/// <summary>Reports: durations and Late review figures over a period.</summary>
[RemoteService]
public interface IReportService
{
    /// <summary>The caller's own Report over the days <paramref name="query" /> asks for; refuses with <see cref="Refusal.InvalidReportPeriod" />.</summary>
    [Authorize]
    Task<MyReport> GetMineAsync(ReportPeriodQuery query, CancellationToken cancellationToken);

    /// <summary>
    ///     The Report of a project the caller may read over the days <paramref name="query" /> asks for; refuses with <see cref="Refusal.UnknownProject" /> and
    ///     <see cref="Refusal.InvalidReportPeriod" />.
    /// </summary>
    [Authorize]
    Task<ProjectReport> GetProjectAsync(long projectId, ReportPeriodQuery query, CancellationToken cancellationToken);
}
