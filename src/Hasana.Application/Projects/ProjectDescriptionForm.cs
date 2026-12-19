using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Projects;

/// <summary>What changing a Project description asks: the project, the new description and the one it replaces.</summary>
public sealed class ProjectDescriptionForm
{
    public long ProjectId { get; set; }

    /// <summary>The new description as Markdown.</summary>
    [MaxTextLength(Refusal.DescriptionTooLong, TaskItem.MAX_TYPED_DESCRIPTION_LENGTH)]
    public string Description { get; set; } = string.Empty;

    /// <summary>The description as the person last saw it.</summary>
    [MaxTextLength(Refusal.DescriptionTooLong, TaskItem.MAX_TYPED_DESCRIPTION_LENGTH)]
    public string PreviousDescription { get; set; } = string.Empty;
}
