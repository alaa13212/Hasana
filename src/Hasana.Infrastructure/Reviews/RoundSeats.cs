namespace Hasana.Infrastructure.Reviews;

/// <summary>Whom a next round asks: the people, the team that routes it, null for none, and the teams the people came through.</summary>
internal readonly record struct RoundSeats(IReadOnlyList<long> PersonIds, long? TeamId, IReadOnlyList<long> ComingFromIds)
{
    public IEnumerable<long> AllTeamIds => ComingFromIds.Concat(TeamId is { } id ? [id] : []).Distinct();
}
