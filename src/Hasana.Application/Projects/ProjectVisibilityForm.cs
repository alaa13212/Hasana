using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Projects;

namespace Hasana.Application.Projects;

/// <summary>What changing a project's visibility asks: the project and who may read it from now on.</summary>
public sealed class ProjectVisibilityForm
{
    public long ProjectId { get; set; }

    [DefinedValue(Refusal.UnknownProjectVisibility)]
    public ProjectVisibility Visibility { get; set; }
}
