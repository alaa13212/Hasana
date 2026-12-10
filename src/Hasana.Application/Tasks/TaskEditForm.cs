using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>What editing a task asks: its name and its description.</summary>
public sealed class TaskEditForm
{
    public long TaskId { get; set; }

    [RequiredText(Refusal.MissingTaskName, TaskItem.MAX_NAME_LENGTH)]
    public string Name { get; set; } = string.Empty;

    /// <summary>The description as HTML; the server keeps only the formatting the editor offers.</summary>
    [MaxTextLength(Refusal.DescriptionTooLong, TaskItem.MAX_DESCRIPTION_LENGTH)]
    public string Description { get; set; } = string.Empty;
}
