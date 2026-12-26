using Hasana.Application.HomePages;
using Hasana.Domain.Teams;

namespace Hasana.Infrastructure.HomePages;

/// <summary>Finds the teams a Widget is about.</summary>
internal interface IWidgetTeams
{
    /// <summary>The teams in use <paramref name="query" /> asks for, by name.</summary>
    Task<IReadOnlyList<Team>> ReadAsync(WidgetTeamsQuery query, CancellationToken cancellationToken);
}
