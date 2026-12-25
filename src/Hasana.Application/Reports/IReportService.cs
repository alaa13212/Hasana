using Hasana.Application.Refusals;
using Hasana.RemoteService;
using Microsoft.AspNetCore.Authorization;

namespace Hasana.Application.Reports;

/// <summary>
///     Reports: durations and Late review figures over a period. A reviewer is named only to themselves and, while the organisation shows named figures, to
///     the leads of their teams and of those above and to workspace admins.
/// </summary>
[RemoteService]
public interface IReportService
{
    /// <summary>The caller's own Report over the days <paramref name="query" /> asks for; refuses with <see cref="Refusal.InvalidReportPeriod" />.</summary>
    [Authorize]
    Task<WorkReport> GetMineAsync(ReportPeriodQuery query, CancellationToken cancellationToken);

    /// <summary>
    ///     The Report of a team with the teams below it over the days <paramref name="query" /> asks for, each task and review counted only for the time those
    ///     teams had the task, private ones too, and remembered as opened by the caller. Refuses with <see cref="Refusal.UnknownTeam" />,
    ///     <see cref="Refusal.ReportNotAllowed" /> and <see cref="Refusal.InvalidReportPeriod" />.
    /// </summary>
    [Authorize]
    Task<WorkReport> GetTeamAsync(long teamId, ReportPeriodQuery query, CancellationToken cancellationToken);

    /// <summary>
    ///     The Report of a project the caller may read over the days <paramref name="query" /> asks for, remembered as opened by them; refuses with
    ///     <see cref="Refusal.UnknownProject" /> and <see cref="Refusal.InvalidReportPeriod" />.
    /// </summary>
    [Authorize]
    Task<WorkReport> GetProjectAsync(long projectId, ReportPeriodQuery query, CancellationToken cancellationToken);

    /// <summary>
    ///     The Report of a portfolio the caller may read, on the projects they may read in it and in the portfolios nested in it at any depth, each task once,
    ///     over the days <paramref name="query" /> asks for, remembered as opened by them; refuses with <see cref="Refusal.UnknownPortfolio" /> and
    ///     <see cref="Refusal.InvalidReportPeriod" />.
    /// </summary>
    [Authorize]
    Task<WorkReport> GetPortfolioAsync(long portfolioId, ReportPeriodQuery query, CancellationToken cancellationToken);
}
