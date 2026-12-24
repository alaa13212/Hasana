using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;

namespace Hasana.Infrastructure.Projects;

/// <summary>What decides which of some people may read which of some projects, at one moment.</summary>
internal sealed record ReadingFacts
{
    public required TeamTree Tree { get; init; }

    public required IReadOnlyCollection<Project> Projects { get; init; }

    public required IReadOnlyCollection<Person> People { get; init; }

    /// <summary>The team memberships of the people.</summary>
    public required IReadOnlyCollection<TeamMembership> Memberships { get; init; }

    /// <summary>The Project members among the people.</summary>
    public required IReadOnlyCollection<ProjectMember> Members { get; init; }
}
