using Hasana.Domain.Teams;

namespace Hasana.Application.Tasks;

/// <summary>The team a task is assigned to.</summary>
public sealed record AssigneeTeam(long Id, string Name)
{
    /// <summary><paramref name="team" /> as a task's assignee.</summary>
    public static AssigneeTeam From(Team team) => new(team.Id, team.Name);

    /// <summary>The team with <paramref name="id" />, known by name.</summary>
    public static AssigneeTeam Named(long id, string name) => new(id, name);
}
