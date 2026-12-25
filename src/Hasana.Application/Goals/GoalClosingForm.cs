using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Goals;

namespace Hasana.Application.Goals;

/// <summary>What closing a goal asks: its result.</summary>
public sealed class GoalClosingForm
{
    public long GoalId { get; set; }

    [Chosen(Refusal.MissingStatusUpdateValue)]
    [DefinedValue(Refusal.UnknownStatusUpdateValue)]
    public GoalStatus? Result { get; set; }
}
