using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.Goals;

/// <summary>What listing goals asks.</summary>
public sealed class GoalsQuery
{
    [DefinedValue(Refusal.UnknownGoalScope)]
    public GoalScope Scope { get; set; }

    /// <summary>The id of the team, for <see cref="GoalScope.Team" />.</summary>
    public long? TeamId { get; set; }
}
