using System.Globalization;
using Hasana.Domain;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Extensions;

public static class FieldAnswerExtensions
{
    /// <summary>What <paramref name="answer" /> reads as: its text, its number written for <paramref name="culture" />, or its option's name among <paramref name="options" />; null when it holds none.</summary>
    public static string? ReadAs(this IFieldAnswer answer, IEnumerable<INamed> options, CultureInfo culture) =>
        answer.Text ?? answer.Number?.ToString(culture) ?? options.NameOf(answer.OptionId);

    /// <summary>The name of the one of <paramref name="items" /> with <paramref name="id" />; null when there is none.</summary>
    public static string? NameOf(this IEnumerable<INamed> items, long? id) => items.FirstOrDefault(item => item.Id == id)?.Name;
}
