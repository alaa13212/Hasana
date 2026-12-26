using Hasana.Application.Refusals;
using Hasana.RemoteService;
using Microsoft.AspNetCore.Authorization;

namespace Hasana.Application.ActivityGrids;

/// <summary>Activity grids: how much work was finished on each day in a project, a team, a portfolio or the organisation.</summary>
[RemoteService]
public interface IActivityGridService
{
    /// <summary>
    ///     The grid of a project or portfolio the caller may read, of any team or of the organisation, with private work counted as a bare number. Refuses with
    ///     <see cref="Refusal.UnknownProject" />, <see cref="Refusal.UnknownTeam" />, <see cref="Refusal.UnknownPortfolio" /> and <see cref="Refusal.InvalidActivityGrid" />.
    /// </summary>
    [Authorize]
    Task<ActivityGridView> GetAsync(ActivityGridQuery query, CancellationToken cancellationToken);

    /// <summary>What was finished on one day of the grid <see cref="GetAsync" /> gives, the latest 10 unless all of it is asked for; refuses as that does.</summary>
    [Authorize]
    Task<ActivityGridDayView> GetDayAsync(ActivityGridDayQuery query, CancellationToken cancellationToken);
}
