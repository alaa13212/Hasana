using Hasana.RemoteService;

namespace Hasana.Application.HomePages;

/// <summary>The deadlines the Upcoming deadlines Widget lists.</summary>
[RemoteService]
public interface IWidgetDeadlinesService
{
    /// <summary>
    ///     What the teams <paramref name="query" /> asks for have due from today until <see cref="WidgetDeadlines.DAYS_AHEAD" /> days ahead, soonest first, or what is past: Due dates
    ///     not paused, Milestones, Target finishes, the ends of open goals' periods and Status updates due.
    /// </summary>
    Task<WidgetDeadlines> GetAsync(WidgetDeadlinesQuery query, CancellationToken cancellationToken);
}
