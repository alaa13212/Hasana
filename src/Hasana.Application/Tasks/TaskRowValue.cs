using System.Globalization;
using Hasana.Application.Extensions;
using Hasana.Domain.Extensions;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>A task's value for the Custom field with <paramref name="FieldId" /> as a list shows it: its number, or in words its text or the name of its option.</summary>
/// <param name="OptionId">The id of the option of a Dropdown field; null for any other kind.</param>
public sealed record TaskRowValue(long FieldId, string? Text, decimal? Number, long? OptionId = null)
{
    /// <summary>What <paramref name="value" />, whose option is loaded, holds.</summary>
    public static TaskRowValue From(TaskFieldValue value) => new(value.CustomFieldId, value.Text ?? value.Option?.Name, value.Number, value.OptionId);

    /// <summary>The task's value for <paramref name="field" />.</summary>
    public static TaskRowValue From(TaskFieldView field) => new(field.FieldId, field.Text ?? field.Options.NameOf(field.OptionId), field.Number, field.OptionId);

    /// <summary>What the value reads as, its number written for <paramref name="culture" />; null when there is none.</summary>
    public string? ReadAs(CultureInfo culture) => Text ?? Number?.ToGroupedString(culture);
}
