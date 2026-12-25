using Hasana.Application.People;
using Hasana.Domain.Goals;
using Hasana.Domain.People;

namespace Hasana.Application.Goals;

/// <summary>The goals at the top of a list, those that sit under no other goal it asks for, and the goals folded open, the period that ends first leading, then by name.</summary>
/// <param name="Periods">The Goal periods of every goal the list has for the caller, shown or not, the first to start leading.</param>
/// <param name="Owners">The Goal owners of the same goals and the person the list is narrowed to, by name.</param>
public sealed record GoalList(IReadOnlyList<GoalListRow> Goals, IReadOnlyList<OpenedGoal> Opened, IReadOnlyList<GoalPeriod> Periods, IReadOnlyList<PersonSummary> Owners)
{
    /// <summary>Whether the list has any goal the caller may read, shown or not.</summary>
    public bool HasGoals => Periods.Count > 0;

    /// <summary>The goals listed under the one with <paramref name="goalId" />; none unless it is folded open.</summary>
    public IReadOnlyList<GoalListRow> SubgoalsOf(long goalId) => Opened.FirstOrDefault(opened => opened.GoalId == goalId)?.Subgoals ?? [];

    /// <summary>The list <paramref name="readout" /> holds.</summary>
    public static GoalList From(GoalListReadout readout)
    {
        ILookup<long, long?> subgoalIds = readout.Connections.ToLookup(connection => connection.GoalId, connection => connection.SubgoalId);
        return new GoalList(readout.Goals, readout.OpenedIds.Select(goalId => OpenedGoal.From(goalId, readout.Subgoals.IntersectBy(subgoalIds[goalId], row => row.Goal.Id))).ToList(),
            readout.Periods, PersonSummary.ByName(readout.Owners));
    }
}

/// <summary>What a list of goals is made of: its top goals, those folded open with what connects them to the goals under them, and what it can be narrowed to.</summary>
/// <param name="OpenedIds">The ids of the goals folded open.</param>
/// <param name="Subgoals">The goals listed under any goal folded open, each once.</param>
public sealed record GoalListReadout(
    IReadOnlyList<GoalListRow> Goals,
    IReadOnlyCollection<long> OpenedIds,
    IReadOnlyList<GoalConnection> Connections,
    IReadOnlyList<GoalListRow> Subgoals,
    IReadOnlyList<GoalPeriod> Periods,
    IReadOnlyList<Person> Owners);
