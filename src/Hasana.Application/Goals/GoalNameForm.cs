using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.Goals;

/// <summary>What renaming a goal asks.</summary>
public sealed class GoalNameForm
{
    public long GoalId { get; set; }

    [ValidDisplayName(Refusal.MissingGoalName)]
    public string Name { get; set; } = string.Empty;
}
