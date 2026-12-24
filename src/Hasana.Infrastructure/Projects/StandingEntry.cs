using Hasana.Domain.Visibility;

namespace Hasana.Infrastructure.Projects;

/// <summary>That a project names a person: with a Project role, as a Required reviewer or as a Follower in one of its Task templates.</summary>
internal sealed record StandingEntry
{
    public required long ProjectId { get; init; }

    /// <summary>The id of the team that owns the project.</summary>
    public required long TeamId { get; init; }

    /// <summary>The project's Visibility.</summary>
    public required ItemVisibility Visibility { get; init; }

    public required long PersonId { get; init; }
}
