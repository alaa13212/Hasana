using Hasana.Domain.People;
using Hasana.Domain.Teams;

namespace Hasana.Application.People;

/// <summary>A person as a workspace admin's list of people shows them.</summary>
public sealed record ListedPerson(long Id, string Name, string Email, bool IsWorkspaceAdmin, bool IsDeactivated)
{
    /// <summary>The teams in use the person has a role in, by name.</summary>
    public IReadOnlyList<PersonTeam> Teams { get; init; } = [];

    /// <summary>The people of <paramref name="people" /> in the same order, each with the teams of their roles in <paramref name="roles" />, which are kept by person and read with their team.</summary>
    public static IReadOnlyList<ListedPerson> ListOf(IEnumerable<Person> people, ILookup<long, TeamMembership> roles) =>
        people.Select(person => new ListedPerson(person.Id, person.Name, person.Email, person.IsWorkspaceAdmin, person.DeactivatedAt is not null) { Teams = roles[person.Id].Select(PersonTeam.From).ToList() }).ToList();

    /// <summary>The person once deactivated.</summary>
    public ListedPerson Deactivated() => this with { IsDeactivated = true };
}
