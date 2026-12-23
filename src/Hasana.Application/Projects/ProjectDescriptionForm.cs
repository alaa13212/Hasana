using Hasana.Application.Validation;

namespace Hasana.Application.Projects;

/// <summary>What changing a Project description asks: the project, the new description and the one it replaces.</summary>
public sealed class ProjectDescriptionForm : DescriptionFormBase
{
    public long ProjectId { get; set; }
}
