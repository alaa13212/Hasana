using System.Linq.Expressions;
using Hasana.Domain.Teams;

namespace Hasana.Application.People;

/// <summary>A team a person has a role in, as their page names it.</summary>
public sealed record PersonTeam(long Id, string Name)
{
    /// <summary>The team of a role, as the database reads it.</summary>
    public static readonly Expression<Func<TeamMembership, PersonTeam>> FROM_MEMBERSHIP = membership => new PersonTeam(membership.TeamId, membership.Team.Name);

    private static readonly Func<TeamMembership, PersonTeam> TEAM_OF = FROM_MEMBERSHIP.Compile();

    /// <summary>The team of a role that was read with its team.</summary>
    public static PersonTeam From(TeamMembership membership) => TEAM_OF(membership);
}
