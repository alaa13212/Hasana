using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Goals;

namespace Hasana.Application.Goals;

/// <summary>What making a goal asks; its members become its Goal members.</summary>
public sealed class NewGoalForm : SharedItemFormBase
{
    [ValidDisplayName(Refusal.MissingGoalName)]
    public string Name { get; set; } = string.Empty;

    /// <summary>The id of the team the goal belongs to; null for an Organisation goal.</summary>
    public long? TeamId { get; set; }

    /// <summary>The id of the goal it is made under; null for none.</summary>
    public long? ParentId { get; set; }

    [ValidGoalPeriod]
    public GoalPeriod? Period { get; set; }
}
