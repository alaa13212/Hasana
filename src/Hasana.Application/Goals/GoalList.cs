using Hasana.Application.People;
using Hasana.Domain.Goals;

namespace Hasana.Application.Goals;

/// <summary>The goals at the top of a list, those that sit under no other goal it asks for, and the goals folded open, the period that ends first leading, then by name.</summary>
/// <param name="Periods">The Goal periods of every goal the list has for the caller, shown or not, the first to start leading.</param>
/// <param name="Owners">The Goal owners of the same goals, by name.</param>
public sealed record GoalList(IReadOnlyList<GoalListRow> Goals, IReadOnlyList<OpenedGoal> Opened, IReadOnlyList<GoalPeriod> Periods, IReadOnlyList<PersonSummary> Owners)
{
    /// <summary>Whether the list has any goal the caller may read, shown or not.</summary>
    public bool HasGoals => Periods.Count > 0;

    /// <summary>The goals listed under the one with <paramref name="goalId" />; none unless it is folded open.</summary>
    public IReadOnlyList<GoalListRow> SubgoalsOf(long goalId) => Opened.FirstOrDefault(opened => opened.GoalId == goalId)?.Subgoals ?? [];
}
