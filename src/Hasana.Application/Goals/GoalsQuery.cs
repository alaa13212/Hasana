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

    /// <summary>The first day of the Goal period the goals run for; null for any.</summary>
    public DateOnly? PeriodStartsOn { get; set; }

    /// <summary>The last day of the Goal period the goals run for; null for any.</summary>
    public DateOnly? PeriodEndsOn { get; set; }

    /// <summary>How the goals are going; null for any way.</summary>
    [DefinedValue(Refusal.UnknownStatusUpdateValue)]
    public GoalStatusFilter? Status { get; set; }

    /// <summary>The id of the Goal owner; null for any or none.</summary>
    public long? OwnerId { get; set; }

    /// <summary>Whether closed goals are listed with the open ones.</summary>
    public bool IsClosedShown { get; set; }

    /// <summary>The ids of the goals folded open, whose sub-goals are listed too: those of the first <see cref="MAX_OPENED" /> that stand in the list.</summary>
    public IReadOnlyList<long> OpenedIds { get; set; } = [];
}
