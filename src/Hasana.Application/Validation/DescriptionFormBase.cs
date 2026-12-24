using Hasana.Application.Refusals;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Validation;

/// <summary>What changing a description asks: the new description and the one it replaces.</summary>
public abstract class DescriptionFormBase
{
    /// <summary>The new description as Markdown.</summary>
    [MaxTextLength(Refusal.DescriptionTooLong, TaskItem.MAX_TYPED_DESCRIPTION_LENGTH)]
    public string Description { get; set; } = string.Empty;

    /// <summary>The description as the person last saw it.</summary>
    [MaxTextLength(Refusal.DescriptionTooLong, TaskItem.MAX_TYPED_DESCRIPTION_LENGTH)]
    public string PreviousDescription { get; set; } = string.Empty;
}
