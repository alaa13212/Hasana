using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Projects;

namespace Hasana.Application.Projects;

/// <summary>What changing a Delivery project's Status cadence asks: the project and how often it owes an update from now on.</summary>
public sealed class StatusCadenceForm
{
    public long ProjectId { get; set; }

    [DefinedValue(Refusal.UnknownStatusCadence, Except = StatusCadence.Quarterly)]
    public StatusCadence Cadence { get; set; }
}
