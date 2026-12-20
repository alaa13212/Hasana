using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>A custom field and a task's value for it; the answer of the field's kind is null while the task has no value.</summary>
/// <param name="ProjectName">The project the field is from, when the caller reads the task in more than one; null otherwise.</param>
/// <param name="ProjectId">The project the field is from, under which the Task pane shows it.</param>
public sealed record TaskFieldView(
    long FieldId,
    string Name,
    CustomFieldKind Kind,
    IReadOnlyList<CustomFieldOptionSummary> Options,
    string? Text,
    decimal? Number,
    long? OptionId,
    string? ProjectName = null,
    long ProjectId = 0)
{
    /// <summary>The view of <paramref name="field" />, which needs its options loaded in order, with the task's <paramref name="value" />, before its project is added.</summary>
    public static TaskFieldView From(CustomField field, TaskFieldValue? value) =>
        new(field.Id, field.Name, field.Kind, field.Options.Select(option => new CustomFieldOptionSummary(option.Id, option.Name)).ToList(),
            value?.Text, value?.Number, value?.OptionId);
}
