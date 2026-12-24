namespace Hasana.Application.ProjectTemplates;

/// <summary>What saving a project as a project template asks, with the project.</summary>
public sealed class ProjectAsTemplateForm : ProjectTemplatePlaceFormBase
{
    public long ProjectId { get; set; }
}
