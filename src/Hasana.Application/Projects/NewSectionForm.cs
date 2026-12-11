using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.Projects;

/// <summary>What adding a section to a project asks: the project and the section's name.</summary>
public sealed class NewSectionForm
{
    public long ProjectId { get; set; }

    [ValidDisplayName(Refusal.MissingSectionName)]
    public string Name { get; set; } = string.Empty;
}
