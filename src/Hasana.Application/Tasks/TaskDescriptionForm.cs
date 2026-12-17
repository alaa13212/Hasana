using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>What changing a task's description asks: the task, the new description and the one it replaces.</summary>
public sealed class TaskDescriptionForm
{
    public long TaskId { get; set; }

    /// <summary>
    ///     The description as Markdown; the server keeps it as written but for the names in its mentions, and counts its length without
    ///     them.
    /// </summary>
    [MaxTextLength(Refusal.DescriptionTooLong, TaskItem.MAX_TYPED_DESCRIPTION_LENGTH)]
    public string Description { get; set; } = string.Empty;

    /// <summary>The description as the person last saw it.</summary>
    [MaxTextLength(Refusal.DescriptionTooLong, TaskItem.MAX_TYPED_DESCRIPTION_LENGTH)]
    public string PreviousDescription { get; set; } = string.Empty;
}
