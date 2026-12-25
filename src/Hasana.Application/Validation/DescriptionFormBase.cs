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

    /// <summary>What the description was written over, for one that waited before it was sent; null for one that replaces whatever stands.</summary>
    public WrittenOver? Over { get; set; }

    /// <summary>Refuses to write <paramref name="description" /> on <paramref name="item" /> over what someone else wrote after what this was written over.</summary>
    /// <exception cref="RefusedException"><see cref="Refusal.DescriptionChangedMeanwhile" /></exception>
    public void RequireStanding(IDescribed item, StoredText description)
    {
        if (Over is null || Turn.IsBefore(item.DescriptionTurn) || description.Value == item.Description || Over.IsStanding(item, Turn))
            return;

        throw new RefusedException(Refusal.DescriptionChangedMeanwhile);
    }
}
