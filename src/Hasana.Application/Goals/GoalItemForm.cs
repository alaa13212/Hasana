using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Goals;

namespace Hasana.Application.Goals;

/// <summary>What connecting an item to a goal and disconnecting it ask.</summary>
public class GoalItemForm
{
    public long GoalId { get; set; }

    [DefinedValue(Refusal.UnknownGoalItemKind)]
    public GoalItemKind Kind { get; set; }

    /// <summary>The id of the goal, project or portfolio.</summary>
    public long ItemId { get; set; }

    /// <summary>The item named.</summary>
    public GoalItem Item => new(Kind, ItemId);
}
