namespace Hasana.Application.Teams;

/// <summary>Those who belong to a team and are not deactivated, strongest role first.</summary>
public sealed record TeamRoster(long TeamId, IReadOnlyList<TeamMember> Members)
{
    /// <summary>The roster of the team with <paramref name="teamId" />, its <paramref name="members" /> in the order a team lists them.</summary>
    public static TeamRoster From(long teamId, IEnumerable<TeamMember> members) =>
        new(teamId, members.OrderBy(member => member.Role).ThenBy(member => member.Name, StringComparer.CurrentCultureIgnoreCase).ToList());
}
