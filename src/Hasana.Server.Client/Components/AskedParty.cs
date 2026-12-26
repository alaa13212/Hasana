using Hasana.Application.People;
using Hasana.Application.Teams;

namespace Hasana.Server.Client.Components;

/// <summary>A person, or a team that picks one, who can be asked to approve or decide.</summary>
/// <param name="Detail">The words that tell a person from another of the same name; null for a team.</param>
public sealed record AskedParty(long Id, string Name, string? Detail, bool IsTeam)
{
    public static AskedParty From(PersonSummary person) => new(person.Id, person.Name, person.Email, IsTeam: false);

    public static AskedParty From(TeamSummary team) => new(team.Id, team.Name, null, IsTeam: true);
}
