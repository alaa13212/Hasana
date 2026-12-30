using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.TaskTemplates;

/// <summary>The value a <see cref="TaskTemplateTask" /> gives for one custom field; only the property of the field's kind is set.</summary>
[PrimaryKey(nameof(TaskTemplateTaskId), nameof(CustomFieldId))]
[Index(nameof(CustomFieldId))]
[Index(nameof(OptionId))]
public sealed class TemplateTaskField : FieldValueBase, IWorkRecord
{
    public long TaskTemplateTaskId { get; set; }

    public TaskTemplateTask TaskTemplateTask { get; set; } = null!;

    /// <summary>The value <paramref name="answer" /> gives for the field with <paramref name="fieldId" />.</summary>
    public static TemplateTaskField Of(long fieldId, IFieldAnswer answer)
    {
        TemplateTaskField value = new() { CustomFieldId = fieldId };
        value.Set(answer);
        return value;
    }
}
