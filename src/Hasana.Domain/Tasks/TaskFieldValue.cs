using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Tasks;

/// <summary>A task's value for one custom field; only the property of the field's kind is set.</summary>
[PrimaryKey(nameof(TaskId), nameof(CustomFieldId))]
[Index(nameof(CustomFieldId))]
public sealed class TaskFieldValue : ITaskScoped
{
    public long TaskId { get; set; }

    public long CustomFieldId { get; set; }

    [StringLength(CustomField.MAX_TEXT_LENGTH)] public string? Text { get; set; }

    public decimal? Number { get; set; }

    /// <summary>The id of the chosen option of a Dropdown field.</summary>
    public long? OptionId { get; set; }

    public TaskItem Task { get; set; } = null!;

    public CustomField CustomField { get; set; } = null!;

    public CustomFieldOption? Option { get; set; }
}
