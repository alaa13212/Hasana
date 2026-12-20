using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Projects;

namespace Hasana.Application.Projects;

/// <summary>What creating a project asks, with its kind; its members become its Project members.</summary>
public sealed class NewProjectForm : NewItemFormBase
{
    [ValidDisplayName(Refusal.MissingProjectName)]
    public override string Name { get; set; } = string.Empty;

    [DefinedValue(Refusal.UnknownProjectKind)]
    public ProjectKind Kind { get; set; } = ProjectKind.Delivery;
}
