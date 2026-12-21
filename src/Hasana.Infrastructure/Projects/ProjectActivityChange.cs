using Hasana.Domain.Projects;
using Hasana.Domain.Visibility;

namespace Hasana.Infrastructure.Projects;

/// <summary>One entry to record in a project's activity history.</summary>
internal readonly record struct ProjectActivityChange(ProjectActivityKind Kind, ItemVisibility? FromVisibility = null, ItemVisibility? ToVisibility = null)
{
    public StatusCadence? FromCadence { get; init; }

    public StatusCadence? ToCadence { get; init; }

    public long? FromOwnerId { get; init; }

    public long? ToOwnerId { get; init; }

    public long? RolePersonId { get; init; }

    public string? FromLabelOrName { get; init; }

    public string? ToLabelOrName { get; init; }

    public ShiftMode? FromShiftMode { get; init; }

    public ShiftMode? ToShiftMode { get; init; }

    public DateOnly? FromDate { get; init; }

    public DateOnly? ToDate { get; init; }

    /// <summary>Who the change is recorded as, when the request has no actor of its own.</summary>
    public long? FallbackActorId { get; init; }
}
