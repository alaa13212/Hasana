using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>What adding to the end of a task's description asks: the task and what is added.</summary>
public sealed class TaskDescriptionAdditionForm
{
    public long TaskId { get; set; }

    /// <summary>What is added, as Markdown.</summary>
    [MaxTextLength(Refusal.DescriptionTooLong, TaskItem.MAX_TYPED_DESCRIPTION_LENGTH)]
    public string Markdown { get; set; } = string.Empty;
}
