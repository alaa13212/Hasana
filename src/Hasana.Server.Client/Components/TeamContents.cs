using Hasana.Application.Capacity;
using Hasana.Application.HomePages;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Teams;

namespace Hasana.Server.Client.Components;

/// <summary>What a team's page shows of the team besides its place in the tree: its members, their Weekly capacities by their ids where the reader may read them, and its active projects.</summary>
public sealed record TeamContents(IReadOnlyList<TeamMember> Members, IReadOnlyList<ProjectSummary> Projects, IReadOnlyDictionary<long, MemberWeeklyCapacities> Capacities)
{
    /// <summary>The team's counts of tasks; null for a retired team.</summary>
    public TeamNumbers? Numbers { get; init; }

    /// <summary>How much open work each member has, by their id; those without any are left out.</summary>
    public IReadOnlyDictionary<long, MemberWork> Work { get; init; } = new Dictionary<long, MemberWork>();
}
