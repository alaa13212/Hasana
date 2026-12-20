using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Projects;

namespace Hasana.Application.Projects;

/// <summary>What changing how a project's tasks shift asks: the project and its Shift mode from now on.</summary>
public sealed class ShiftModeForm
{
    public long ProjectId { get; set; }

    [DefinedValue(Refusal.UnknownShiftMode)]
    public ShiftMode ShiftMode { get; set; }
}
