using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Projects;

namespace Hasana.Application.ProjectTemplates;

/// <summary>What making a project template from nothing asks, with the kind of project it is for.</summary>
public sealed class NewProjectTemplateForm : ProjectTemplatePlaceFormBase
{
    [DefinedValue(Refusal.UnknownProjectKind)]
    public ProjectKind Kind { get; set; } = ProjectKind.Delivery;
}
