using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Projects;

namespace Hasana.Application.Import;

/// <summary>The kind of project a crawled project arrives as.</summary>
public sealed class ProjectKindChoice
{
    public long ProjectId { get; set; }

    [DefinedValue(Refusal.UnknownProjectKind)]
    public ProjectKind Kind { get; set; }
}
