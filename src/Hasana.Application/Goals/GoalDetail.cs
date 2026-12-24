using Hasana.Application.People;
using Hasana.Domain.Goals;

namespace Hasana.Application.Goals;

/// <summary>A goal's page: what the goal is, whether the caller may change it, and its latest activity.</summary>
/// <param name="TeamId">The id of the goal's team; null for an Organisation goal, as is <paramref name="TeamName" />.</param>
public sealed record GoalDetail(
    long Id,
    string Name,
    long? TeamId,
    string? TeamName,
    PersonSummary? Owner,
    GoalPeriod Period,
    bool IsOverdue,
    bool CanEdit,
    string Description,
    string DescriptionHtml,
    IReadOnlyList<GoalActivityView> LatestActivity,
    bool HasMoreActivity,
    GoalCalendar Calendar)
{
    /// <summary>The page of <paramref name="goal" />, whose team and owner are loaded, with what <paramref name="readout" /> holds.</summary>
    public static GoalDetail From(Goal goal, GoalReadout readout) =>
        new(goal.Id, goal.Name, goal.TeamId, goal.Team?.Name, goal.Owner is null ? null : PersonSummary.From(goal.Owner), goal.Period, goal.Period.IsPastOn(readout.Calendar.Today),
            readout.CanEdit, readout.Description, readout.DescriptionHtml, readout.LatestActivity, readout.HasMoreActivity, readout.Calendar);
}

/// <summary>What a goal's page adds to the goal: whether the caller may change it, its description as shown to them, its latest activity and what picking a period needs.</summary>
public sealed record GoalReadout(
    bool CanEdit,
    string Description,
    string DescriptionHtml,
    IReadOnlyList<GoalActivityView> LatestActivity,
    bool HasMoreActivity,
    GoalCalendar Calendar);
