using Hasana.Application.People;
using Hasana.Domain.Teams;

namespace Hasana.Application.Tasks;

/// <summary>A team a task can be assigned to, with the people of it who can be named.</summary>
public sealed record TeamChoice(long Id, string Name, IReadOnlyList<PersonSummary> People)
{
    /// <summary>Whether assigning the team the task is refused without one of its Offered forms.</summary>
    public bool IsFormRequired { get; init; }

    /// <summary><paramref name="team" /> with the <paramref name="people" /> of it who can be named.</summary>
    public static TeamChoice From(Team team, IEnumerable<PersonSummary> people) => new(team.Id, team.Name, people.ToList());

    /// <summary>The team with <paramref name="teamId" /> with <paramref name="person" /> alone, whose name is not told.</summary>
    public static TeamChoice OfOnly(long teamId, PersonSummary person) => new(teamId, string.Empty, [person]);

    /// <summary>The team with none of its people named.</summary>
    public TeamChoice WithNobody() => this with { People = [] };

    /// <summary>The team, asking for a Form when it is one of <paramref name="teamIds" />.</summary>
    public TeamChoice RequiringFormIn(IReadOnlySet<long> teamIds) => this with { IsFormRequired = teamIds.Contains(Id) };
}
