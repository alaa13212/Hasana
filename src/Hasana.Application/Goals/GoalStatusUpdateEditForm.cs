using Hasana.Application.Projects;
using Hasana.Domain.Goals;

namespace Hasana.Application.Goals;

/// <summary>What editing a goal's Status update asks; one with a closing status needs no title.</summary>
public sealed class GoalStatusUpdateEditForm : StatusUpdateEditFormBase<GoalStatus>
{
    public override bool IsTitleNeeded => Value is not { } value || !GoalStatusUpdate.CLOSING_VALUES.Contains(value);
}
