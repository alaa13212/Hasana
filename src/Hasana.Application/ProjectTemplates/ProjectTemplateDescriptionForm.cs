using Hasana.Application.Validation;

namespace Hasana.Application.ProjectTemplates;

/// <summary>What changing the description of a project template asks: the template and the new description.</summary>
public sealed class ProjectTemplateDescriptionForm : DescriptionFormBase
{
    public long TemplateId { get; set; }
}
