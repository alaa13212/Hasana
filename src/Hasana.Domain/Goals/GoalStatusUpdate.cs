using Hasana.Domain.Projects;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Goals;

/// <summary>A goal's report of how it is going, or of how it ended.</summary>
[Index(nameof(GoalId), nameof(PostedAt))]
public sealed class GoalStatusUpdate : StatusUpdateBase<GoalStatus>
{
    /// <summary>The statuses of an open goal.</summary>
    public static readonly IReadOnlyList<GoalStatus> OPEN_VALUES = [GoalStatus.OnTrack, GoalStatus.AtRisk, GoalStatus.OffTrack];

    /// <summary>The statuses a goal closes with.</summary>
    public static readonly IReadOnlyList<GoalStatus> CLOSING_VALUES = [GoalStatus.Achieved, GoalStatus.PartlyAchieved, GoalStatus.Missed, GoalStatus.Dropped];

    public long GoalId { get; set; }

    /// <summary>How far the goal was when the update was posted; null for a goal without a measure and for an imported update that did not close the goal.</summary>
    public GoalStanding? Progress { get; set; }

    public Goal Goal { get; set; } = null!;

    /// <summary>Whether <paramref name="status" /> is one of an open goal, rather than one a goal closes with.</summary>
    public static bool IsOpen(GoalStatus status) => OPEN_VALUES.Contains(status);
}
