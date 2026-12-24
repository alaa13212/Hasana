using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Goals;

namespace Hasana.Application.Goals;

/// <summary>What making a goal asks.</summary>
public sealed class NewGoalForm
{
    [ValidDisplayName(Refusal.MissingGoalName)]
    public string Name { get; set; } = string.Empty;

    /// <summary>The id of the team the goal belongs to; null for an Organisation goal.</summary>
    public long? TeamId { get; set; }

    [ValidGoalPeriod]
    public GoalPeriod? Period { get; set; }
}
