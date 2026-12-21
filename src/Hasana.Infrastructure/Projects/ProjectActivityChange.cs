using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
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

    public long? MilestoneId { get; init; }

    /// <summary>Who the change is recorded as, when the request has no actor of its own.</summary>
    public long? FallbackActorId { get; init; }

    /// <summary>A milestone entry of <paramref name="kind" /> for <paramref name="milestone" />.</summary>
    public static ProjectActivityChange OfMilestone(ProjectActivityKind kind, TaskItem milestone) => new(kind) { MilestoneId = milestone.Id, ToLabelOrName = milestone.Name };

    /// <summary>The entry of <paramref name="milestone" />'s date moving as <paramref name="move" /> says.</summary>
    public static ProjectActivityChange OfMilestoneMoved(TaskItem milestone, DateMove move) =>
        OfMilestone(ProjectActivityKind.MilestoneMoved, milestone) with { FromDate = move.From, ToDate = move.To };
}
