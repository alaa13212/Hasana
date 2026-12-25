namespace Hasana.Domain.Goals;

/// <summary>How a <see cref="GoalStatusUpdate" /> says its goal is going, or how the goal ended.</summary>
public enum GoalStatus
{
    OnTrack,
    AtRisk,
    OffTrack,

    /// <summary>Closed, its target reached.</summary>
    Achieved,

    /// <summary>Closed, its target reached in part.</summary>
    PartlyAchieved,

    /// <summary>Closed, its target not reached.</summary>
    Missed,

    /// <summary>Closed, no longer aimed for.</summary>
    Dropped,
}
