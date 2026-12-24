using Hasana.Application.Refusals;
using Hasana.Domain.Goals;

namespace Hasana.Application.Validation;

/// <summary>The answer is a Goal period whose dates are those its kind and number say.</summary>
public sealed class ValidGoalPeriodAttribute() : RefusalAttributeBase(Refusal.InvalidGoalPeriod)
{
    public override bool IsValid(object? value) => value is GoalPeriod { IsConsistent: true };
}
