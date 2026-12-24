using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Goals;

namespace Hasana.Application.Goals;

/// <summary>What setting the weight of a connected item asks.</summary>
public sealed class GoalItemWeightForm : GoalItemForm
{
    [PositiveNumber(Refusal.InvalidGoalWeight, Max = GoalConnection.MAX_WEIGHT)]
    public int Weight { get; set; }
}
