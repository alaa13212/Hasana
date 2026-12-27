using System.Globalization;
using Hasana.Application.Extensions;
using Hasana.Domain;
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
    long ProjectId = 0) : IFieldSummary, IFieldAnswer
{
    long INamed.Id => FieldId;

    /// <summary>The view of <paramref name="field" />, which needs its options loaded in order, with what <paramref name="readout" /> read beside it.</summary>
    public static TaskFieldView From(CustomField field, TaskFieldReadout readout) =>
        new(field.Id, field.Name, field.Kind, field.Options.Select(CustomFieldOptionSummary.From).ToList(),
            readout.Value?.Text, readout.Value?.Number, readout.Value?.OptionId, readout.ProjectName, readout.ProjectId);

    /// <summary>This field with <paramref name="answer" /> in place of the task's value.</summary>
    public TaskFieldView Answered(FieldAnswerFormBase answer) =>
        this with { Text = string.IsNullOrWhiteSpace(answer.Text) ? null : answer.Text.Trim(), Number = answer.Number, OptionId = answer.OptionId };

    /// <summary>What the task's value reads as, its number written for <paramref name="culture" />; null when it has none.</summary>
    public string? ReadAs(CultureInfo culture) => this.ReadAs(Options, culture);
}
