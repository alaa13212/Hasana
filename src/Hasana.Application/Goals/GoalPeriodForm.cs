using Hasana.Application.Validation;
using Hasana.Domain.Goals;

namespace Hasana.Application.Goals;

/// <summary>What changing a Goal period asks.</summary>
public sealed class GoalPeriodForm
{
    public long GoalId { get; set; }

    [ValidGoalPeriod]
    public GoalPeriod? Period { get; set; }
}
