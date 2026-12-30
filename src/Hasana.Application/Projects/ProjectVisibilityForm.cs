using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Visibility;

namespace Hasana.Application.Projects;

/// <summary>What changing a project's visibility asks: the project and who may read it from now on.</summary>
public sealed class ProjectVisibilityForm
{
    public long ProjectId { get; set; }

    [DefinedValue(Refusal.UnknownVisibility)]
    public ItemVisibility Visibility { get; set; }

    /// <summary>What the caller answered about those who lose their Project role or required review; null when they were not asked.</summary>
    public StandingLossAnswer? Losses { get; set; }
}
