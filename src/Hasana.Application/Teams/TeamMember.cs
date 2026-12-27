using Hasana.Application.People;
using Hasana.Domain.Teams;

namespace Hasana.Application.Teams;

/// <summary>A person who belongs to a team, with their role in it.</summary>
public sealed record TeamMember(long PersonId, string Name, TeamRole Role)
{
    /// <summary>A person as a member with <paramref name="role" />.</summary>
    public static TeamMember From(PersonSummary person, TeamRole role) => new(person.Id, person.Name, role);

    /// <summary>The member with another role.</summary>
    public TeamMember With(TeamRole role) => this with { Role = role };
}
