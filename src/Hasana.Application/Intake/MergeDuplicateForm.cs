using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.Intake;

/// <summary>What merging an Intake item as a duplicate asks: the task and the one it repeats.</summary>
public sealed class MergeDuplicateForm
{
    public long TaskId { get; set; }

    /// <summary>The id of the task that stays; null until one is picked.</summary>
    [Chosen(Refusal.MissingTask, Refusal.UnknownTask)]
    public long? OriginalId { get; set; }

    /// <summary>Whether the notices wait until the person closes the offer to undo the merge.</summary>
    public bool IsNoticeHeld { get; set; }
}
