using Hasana.Application.Validation;

namespace Hasana.Application.Projects;

/// <summary>What changing a Project description asks: the project, the new description and whether its writer is done with it.</summary>
public sealed class ProjectDescriptionForm : MentioningDescriptionFormBase
{
    public long ProjectId { get; set; }
}
