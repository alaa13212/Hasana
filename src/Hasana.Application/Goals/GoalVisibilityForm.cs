using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Visibility;

namespace Hasana.Application.Goals;

/// <summary>What changing a goal's visibility asks: the goal and who may read it from now on.</summary>
public sealed class GoalVisibilityForm
{
    public long GoalId { get; set; }

    [DefinedValue(Refusal.UnknownVisibility)]
    public ItemVisibility Visibility { get; set; }
}
