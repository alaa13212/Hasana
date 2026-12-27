using Hasana.Application.HomePages;
using Hasana.Application.Teams;

namespace Hasana.Server.Client.Components;

/// <summary>What the list of teams shows beside each team: its members and how much work it has, both by the team's id.</summary>
public sealed record TeamsAtWork(IReadOnlyDictionary<long, IReadOnlyList<TeamMember>> Members, IReadOnlyDictionary<long, TeamNumbers> Numbers)
{
    /// <summary>What <paramref name="rosters" /> and <paramref name="numbers" /> tell of the teams.</summary>
    public static TeamsAtWork From(IReadOnlyList<TeamRoster> rosters, IReadOnlyList<TeamNumbers> numbers) =>
        new(rosters.ToDictionary(roster => roster.TeamId, roster => roster.Members), numbers.ToDictionary(team => team.TeamId));

    /// <summary>Those in the team with <paramref name="teamId" />.</summary>
    public IReadOnlyList<TeamMember> MembersOf(long teamId) => Members.GetValueOrDefault(teamId) ?? [];
}
