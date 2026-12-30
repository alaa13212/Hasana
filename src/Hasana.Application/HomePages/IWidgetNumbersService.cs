using Hasana.RemoteService;

namespace Hasana.Application.HomePages;

/// <summary>The counts the My numbers and Team numbers Widgets show.</summary>
[RemoteService]
public interface IWidgetNumbersService
{
    /// <summary>The counts of the caller's own work.</summary>
    Task<MyNumbers> GetMineAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     The counts of each team <paramref name="query" /> asks for, by name; whoever asks reads the same ones, private work included, and whether they count work the caller cannot
    ///     read. A team that is not there or is retired is left out.
    /// </summary>
    Task<IReadOnlyList<TeamNumbers>> GetTeamsAsync(WidgetTeamsQuery query, CancellationToken cancellationToken);
}
