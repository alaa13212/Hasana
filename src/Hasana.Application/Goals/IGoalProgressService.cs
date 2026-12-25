using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Goals;

/// <summary>
///     How a goal is measured and the values set for it by hand. Whoever may change the goal changes how it is measured, which its activity keeps; they and an Organisation
///     goal's owner set and remove its values, which only its progress line keeps. Reaching the target tells nobody and closes nothing. Once the goal is closed none of it changes, and each is refused with <see cref="Refusal.GoalClosed" />. An agent changes none of it: it is
///     refused with <see cref="Refusal.GoalChangeNotForAgents" />.
/// </summary>
[RemoteService]
public interface IGoalProgressService
{
    /// <summary>A goal's measure and values; refuses with <see cref="Refusal.UnknownGoal" />.</summary>
    Task<GoalProgress> GetProgressAsync(long goalId, CancellationToken cancellationToken);

    /// <summary>
    ///     Changes how a goal is measured. Another way or unit takes the goal back to its starting value on a new line, its values so far kept as earlier ones; another
    ///     starting value or target keeps the line. Refuses with <see cref="Refusal.UnknownGoal" />, with <see cref="Refusal.GoalChangeNotAllowed" /> and with
    ///     <see cref="Refusal.GoalMeasureChanged" /> when the line or any part of the measure is no longer the one the caller saw.
    /// </summary>
    Task SetMeasureAsync(GoalMeasureForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Sets a goal's current value; refuses with <see cref="Refusal.UnknownGoal" />, with <see cref="Refusal.GoalValueNotAllowed" /> and with
    ///     <see cref="Refusal.GoalMeasureChanged" /> when the line is no longer the one the caller saw or the goal has no measure.
    /// </summary>
    Task SetValueAsync(GoalValueForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Removes any value set for a goal, an earlier one too, and keeps no record of it; the value before the latest is current again once that is removed. Refuses with
    ///     <see cref="Refusal.UnknownGoal" />, with <see cref="Refusal.GoalValueNotAllowed" /> and with <see cref="Refusal.UnknownGoalValue" />.
    /// </summary>
    Task RemoveValueAsync(long goalId, long valueId, CancellationToken cancellationToken);
}
