using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Projects;

namespace Hasana.Application.Goals;

/// <summary>What changing a goal's Status cadence asks: the goal and how often it owes an update from now on.</summary>
public sealed class GoalCadenceForm
{
    public long GoalId { get; set; }

    [DefinedValue(Refusal.UnknownStatusCadence)]
    public StatusCadence Cadence { get; set; }
}
