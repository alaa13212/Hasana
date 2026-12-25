using Hasana.Application.Goals;
using Hasana.Application.Refusals;
using Hasana.Domain.Goals;

namespace Hasana.Infrastructure.Goals;

/// <summary>How far goals are.</summary>
internal interface IGoalStandings
{
    /// <summary>How far <paramref name="goal" /> is: a closed one as it was when it closed, an automatic one worked out now from every item that counts, whoever may read it; null for a goal without a measure or with nothing that counts.</summary>
    Task<GoalStanding?> ReadAsync(Goal goal, CancellationToken cancellationToken);

    /// <summary>
    ///     Adds the value <paramref name="form" /> holds to the line of <paramref name="goal" />, which the caller holds, and answers how far the goal then is; refuses with
    ///     <see cref="Refusal.GoalMeasureChanged" /> as <see cref="RequireLine" /> does and for a goal not measured by hand.
    /// </summary>
    GoalStanding SetValue(Goal goal, GoalValueForm form);

    /// <summary>Refuses with <see cref="Refusal.GoalMeasureChanged" /> once <paramref name="line" /> is no longer the goal's progress line.</summary>
    void RequireLine(Goal goal, int line);
}
