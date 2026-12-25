using Hasana.Application.Validation;

namespace Hasana.Application.Goals;

/// <summary>What changing a goal's description asks: the goal, the new description and whether its writer is done with it.</summary>
public sealed class GoalDescriptionForm : MentioningDescriptionFormBase
{
    public long GoalId { get; set; }
}
