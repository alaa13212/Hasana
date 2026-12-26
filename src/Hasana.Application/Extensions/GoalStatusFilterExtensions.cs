using Hasana.Application.Goals;
using Hasana.Domain.Goals;

namespace Hasana.Application.Extensions;

public static class GoalStatusFilterExtensions
{
    /// <summary>The status the filter leaves; null for one that leaves goals by something else.</summary>
    public static GoalStatus? ToStatus(this GoalStatusFilter filter) => filter switch
    {
        GoalStatusFilter.OnTrack => GoalStatus.OnTrack,
        GoalStatusFilter.AtRisk => GoalStatus.AtRisk,
        GoalStatusFilter.OffTrack => GoalStatus.OffTrack,
        GoalStatusFilter.Achieved => GoalStatus.Achieved,
        GoalStatusFilter.PartlyAchieved => GoalStatus.PartlyAchieved,
        GoalStatusFilter.Missed => GoalStatus.Missed,
        GoalStatusFilter.Dropped => GoalStatus.Dropped,
        _ => null,
    };

    /// <summary>The filter that leaves the goals with <paramref name="status" />, null for those without one.</summary>
    public static GoalStatusFilter ToFilter(this GoalStatus? status) => status is null ? GoalStatusFilter.NoStatus : Enum.GetValues<GoalStatusFilter>().First(filter => filter.ToStatus() == status);

    /// <summary>Whether the filter leaves only closed goals.</summary>
    public static bool IsOfClosed(this GoalStatusFilter filter) => filter.ToStatus() is { } status && !GoalStatusUpdate.OPEN_VALUES.Contains(status);
}
