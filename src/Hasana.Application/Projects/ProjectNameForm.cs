using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.Projects;

/// <summary>What renaming a project asks.</summary>
public sealed class ProjectNameForm
{
    public long ProjectId { get; set; }

    [ValidDisplayName(Refusal.MissingProjectName)]
    public string Name { get; set; } = string.Empty;
}
