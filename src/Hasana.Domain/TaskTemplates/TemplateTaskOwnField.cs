using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.TaskTemplates;

/// <summary>The value a <see cref="TaskTemplateTask" /> of a project template gives for one of that template's own fields.</summary>
[PrimaryKey(nameof(TaskTemplateTaskId), nameof(FieldId))]
[Index(nameof(FieldId))]
[Index(nameof(OptionId))]
public sealed class TemplateTaskOwnField : StoredAnswerBase
{
    public long TaskTemplateTaskId { get; set; }

    public long FieldId { get; set; }

    public TaskTemplateTask TaskTemplateTask { get; set; } = null!;

    public ProjectTemplateField Field { get; set; } = null!;

    // ReSharper disable once UnusedAutoPropertyAccessor.Global
    public ProjectTemplateFieldOption? Option { get; set; }

    /// <summary>The value <paramref name="answer" /> gives for the field with <paramref name="fieldId" />.</summary>
    public static TemplateTaskOwnField Of(long fieldId, IFieldAnswer answer)
    {
        TemplateTaskOwnField value = new() { FieldId = fieldId };
        value.Set(answer);
        return value;
    }
}
