using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Goals;

/// <summary>
///     How a goal is measured, how far it is and its values over time. Whoever may change the goal changes its measure; they and an Organisation goal's owner set and remove values by hand.
///     An automatic goal is worked out when read, the same for every reader, and keeps one value a day.
///     A change is refused with <see cref="Refusal.GoalClosed" /> once the goal is closed, and with <see cref="Refusal.GoalChangeNotForAgents" /> for an agent.
/// </summary>
[RemoteService]
public interface IGoalProgressService
{
    /// <summary>A goal's measure and values; refuses with <see cref="Refusal.UnknownGoal" />.</summary>
    Task<GoalProgress> GetProgressAsync(long goalId, CancellationToken cancellationToken);

    /// <summary>
    ///     Changes how a goal is measured. Another way or unit begins a new line, at the starting value for a goal measured by hand, its values so far kept as earlier ones; another
    ///     starting value or target keeps the line. Refuses with <see cref="Refusal.UnknownGoal" />, with <see cref="Refusal.GoalChangeNotAllowed" /> and with
    ///     <see cref="Refusal.GoalMeasureChanged" /> when the line or any part of the measure is no longer the one the caller saw.
    /// </summary>
    Task SetMeasureAsync(GoalMeasureForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Sets a goal's current value; refuses with <see cref="Refusal.UnknownGoal" />, with <see cref="Refusal.GoalValueNotAllowed" /> and with
    ///     <see cref="Refusal.GoalMeasureChanged" /> when the line is no longer the one the caller saw or the goal is not measured by hand.
    /// </summary>
    Task SetValueAsync(GoalValueForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Removes any value set by hand for a goal, an earlier one too, and keeps no record of it; the value before the latest is current again once that is removed. Refuses with
    ///     <see cref="Refusal.UnknownGoal" />, with <see cref="Refusal.GoalValueNotAllowed" /> and with <see cref="Refusal.UnknownGoalValue" />, for one kept by the day or brought by an import too.
    /// </summary>
    Task RemoveValueAsync(long goalId, long valueId, CancellationToken cancellationToken);
}
