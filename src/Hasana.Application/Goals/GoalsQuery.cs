using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.Goals;

/// <summary>What listing goals asks.</summary>
public sealed class GoalsQuery
{
    /// <summary>The most goals folded open at once whose sub-goals are listed.</summary>
    public const int MAX_OPENED = 200;

    [DefinedValue(Refusal.UnknownGoalScope)]
    public GoalScope Scope { get; set; }

    /// <summary>The id of the team, for <see cref="GoalScope.Team" />.</summary>
    public long? TeamId { get; set; }

    /// <summary>The Goal periods the goals run for, any of them; empty for every period.</summary>
    public IReadOnlyList<GoalPeriodDates> Periods { get; set; } = [];

    /// <summary>How the goals are going, any of these ways; empty for every way.</summary>
    [DefinedValues(Refusal.UnknownStatusUpdateValue)]
    public IReadOnlyList<GoalStatusFilter> Statuses { get; set; } = [];

    /// <summary>The ids of the Goal owners, any of them, null for a goal without one; empty for every goal.</summary>
    public IReadOnlyList<long?> OwnerIds { get; set; } = [];

    /// <summary>Whether closed goals are listed with the open ones.</summary>
    public bool IsClosedShown { get; set; }

    /// <summary>The ids of the goals folded open, whose sub-goals are listed too: those of the first <see cref="MAX_OPENED" /> that stand in the list.</summary>
    public IReadOnlyList<long> OpenedIds { get; set; } = [];

    /// <summary>Whether every goal with sub-goals is folded open, beside those of <see cref="OpenedIds" />, the ones nearest the top first and no more than <see cref="MAX_OPENED" /> in all.</summary>
    public bool IsUnfolded { get; set; }
}
