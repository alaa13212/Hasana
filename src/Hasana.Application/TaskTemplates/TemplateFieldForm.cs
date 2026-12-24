using System.Text.Json.Serialization;
using Hasana.Application.Tasks;

namespace Hasana.Application.TaskTemplates;

/// <summary>The value a task of a Task template gives for one custom field, as it is saved.</summary>
public sealed class TemplateFieldForm : FieldAnswerFormBase
{
    /// <summary>Whether the answer gives the field a value.</summary>
    [JsonIgnore]
    public bool HasValue => !string.IsNullOrWhiteSpace(Text) || Number is not null || OptionId is not null;

    /// <summary>The answer that keeps the value of <paramref name="field" /> as it is.</summary>
    public static TemplateFieldForm From(TaskFieldView field) => new() { FieldId = field.FieldId, Text = field.Text ?? string.Empty, Number = field.Number, OptionId = field.OptionId };
}
