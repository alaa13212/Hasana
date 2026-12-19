using Hasana.Domain.Projects;

namespace Hasana.Infrastructure.Projects;

/// <summary>One entry to record in a project's activity history.</summary>
internal readonly record struct ProjectActivityChange(ProjectActivityKind Kind, ProjectVisibility? FromVisibility = null, ProjectVisibility? ToVisibility = null)
{
    public long? FromOwnerId { get; init; }

    public long? ToOwnerId { get; init; }

    public long? RolePersonId { get; init; }

    public string? FromText { get; init; }

    public string? ToText { get; init; }

    /// <summary>Who the change is recorded as, when the request has no actor of its own.</summary>
    public long? FallbackActorId { get; init; }
}
