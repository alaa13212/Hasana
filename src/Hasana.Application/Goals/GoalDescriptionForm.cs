using Hasana.Application.Validation;

namespace Hasana.Application.Goals;

/// <summary>What changing a goal's description asks: the goal, the new description and the one it replaces.</summary>
public sealed class GoalDescriptionForm : DescriptionFormBase
{
    public long GoalId { get; set; }
}
