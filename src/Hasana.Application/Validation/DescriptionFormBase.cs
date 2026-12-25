using Hasana.Application.Refusals;
using Hasana.Domain.Comments;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Validation;

/// <summary>What changing a description asks: the new description.</summary>
public abstract class DescriptionFormBase
{
    /// <summary>The new description as Markdown.</summary>
    [MaxTextLength(Refusal.DescriptionTooLong, TaskItem.MAX_TYPED_DESCRIPTION_LENGTH)]
    public string Description { get; set; } = string.Empty;

    /// <summary>Which of its editor's saves this is; an earlier one changes nothing once a later one stands.</summary>
    public SaveTurn Turn { get; set; } = new();
}
