using Hasana.Application.People;
using Hasana.Domain.Teams;

namespace Hasana.Application.Tasks;

/// <summary>A team a task can be assigned to, with the people of it who can be named.</summary>
public sealed record TeamChoice(long Id, string Name, IReadOnlyList<PersonSummary> People)
{
    /// <summary><paramref name="team" /> with the <paramref name="people" /> of it who can be named.</summary>
    public static TeamChoice From(Team team, IEnumerable<PersonSummary> people) => new(team.Id, team.Name, people.ToList());

    /// <summary>The team with none of its people named.</summary>
    public TeamChoice WithNobody() => this with { People = [] };
}
