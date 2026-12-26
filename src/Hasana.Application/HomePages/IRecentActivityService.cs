using Hasana.RemoteService;

namespace Hasana.Application.HomePages;

/// <summary>What the Recent activity Widget tells of.</summary>
[RemoteService]
public interface IRecentActivityService
{
    /// <summary>
    ///     What was done in the last <see cref="RecentActivity.DAYS" /> days in the work and goals of the teams <paramref name="query" /> asks for that the caller may read, newest first.
    ///     What one Actor did of one kind on one day, and in one project for tasks, is one line. What came from Asana is left out.
    /// </summary>
    Task<RecentActivity> GetAsync(RecentActivityQuery query, CancellationToken cancellationToken);

    /// <summary>Everything folded into one line <see cref="GetAsync" /> gives, newest first; nothing when the line is no longer there.</summary>
    Task<IReadOnlyList<RecentActivityItem>> GetRepeatsAsync(ActivityRepeatsQuery query, CancellationToken cancellationToken);
}
