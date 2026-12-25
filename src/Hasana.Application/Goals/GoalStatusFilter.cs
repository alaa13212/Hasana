namespace Hasana.Application.Goals;

/// <summary>What a list of goals is narrowed to by how each goal is going.</summary>
public enum GoalStatusFilter
{
    /// <summary>Open goals whose Status updates have given them no status.</summary>
    NoStatus,

    OnTrack,
    AtRisk,
    OffTrack,

    /// <summary>Goals open past their period, whatever their status.</summary>
    Overdue,

    Achieved,
    PartlyAchieved,
    Missed,
    Dropped,
}
