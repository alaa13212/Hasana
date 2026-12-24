using Hasana.Application.Refusals;
using Hasana.Domain.Goals;

namespace Hasana.Application.Validation;

/// <summary>The answer is a number <see cref="GoalMeasure.Accepts" />.</summary>
public sealed class GoalNumberAttribute() : RefusalAttributeBase(Refusal.InvalidGoalNumber)
{
    public override bool IsValid(object? value) => value is decimal number && GoalMeasure.Accepts(number);
}
