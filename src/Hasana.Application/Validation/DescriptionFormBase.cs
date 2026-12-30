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

    /// <summary>Which of its editor's saves this is; one taken before, or older than one taken, changes nothing.</summary>
    public SaveTurn Turn { get; set; } = new();

    /// <summary>What the description was written over, for one that waited before it was sent; null for one that replaces whatever stands.</summary>
    public WrittenOver? Over { get; set; }

    /// <summary>Which writing of the description its writer started from; null for a save that does not tell.</summary>
    public int? StartedFrom { get; set; }
}
