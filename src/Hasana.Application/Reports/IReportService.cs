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
}
