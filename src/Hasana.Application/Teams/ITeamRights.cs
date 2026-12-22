using Hasana.Domain.Teams;

namespace Hasana.Application.Teams;

/// <summary>The one answer to "what may this person do to this team", on the server only, never called over HTTP.</summary>
public interface ITeamRights
{
    /// <summary>
    ///     What <paramref name="personId" /> may do to <paramref name="teamId" />, including the lead and Dispatcher
    ///     rights that flow down from teams above; none when no team has the id.
    /// </summary>
    Task<TeamRights> GetAsync(long personId, long teamId, CancellationToken cancellationToken);

    /// <summary>What <paramref name="personId" /> may do to each of <paramref name="teamIds" />, by team id, as <see cref="GetAsync" /> says.</summary>
    Task<IReadOnlyDictionary<long, TeamRights>> GetEachAsync(long personId, IEnumerable<long> teamIds, CancellationToken cancellationToken);
}
