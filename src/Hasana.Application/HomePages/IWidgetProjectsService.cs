using Hasana.RemoteService;

namespace Hasana.Application.HomePages;

/// <summary>The projects the Projects Widget lists.</summary>
[RemoteService]
public interface IWidgetProjectsService
{
    /// <summary>
    ///     The projects neither completed nor archived of the teams <paramref name="query" /> asks for and those the caller pinned. Delivery projects lead: Off track, At risk, then
    ///     late ones, then the others, each by Target finish. Backlogs follow by name.
    /// </summary>
    Task<WidgetProjects> GetAsync(WidgetProjectsQuery query, CancellationToken cancellationToken);
}
