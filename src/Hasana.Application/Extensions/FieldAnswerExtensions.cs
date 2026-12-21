using System.Globalization;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Extensions;

public static class FieldAnswerExtensions
{
    /// <summary>What <paramref name="answer" /> reads as: its text, its number written for <paramref name="culture" />, or its option's name among those of <paramref name="field" />; null when it holds none.</summary>
    public static string? ReadAs(this IFieldAnswer answer, IFieldSummary field, CultureInfo culture) =>
        answer.Text ?? answer.Number?.ToString(culture) ?? field.Options.NameOf(answer.OptionId);

    /// <summary>The name of the option with <paramref name="optionId" />; null when there is none.</summary>
    public static string? NameOf(this IEnumerable<CustomFieldOptionSummary> options, long? optionId) => options.FirstOrDefault(option => option.Id == optionId)?.Name;
}
