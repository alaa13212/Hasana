using Hasana.Application.Refusals;
using Hasana.Domain.Extensions;
using Hasana.Domain.Projects;

namespace Hasana.Application.Validation;

/// <summary>The answer is one of the Status cadences a Delivery project may have.</summary>
public sealed class ProjectStatusCadenceAttribute() : RefusalAttributeBase(Refusal.UnknownStatusCadence)
{
    public override bool IsValid(object? value) => value is StatusCadence cadence && StatusCadenceExtensions.OF_PROJECTS.Contains(cadence);
}
