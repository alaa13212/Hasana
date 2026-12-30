using Hasana.Domain;
using Hasana.Domain.Extensions;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Extensions;

public static class FieldAnswerExtensions
{
    /// <summary>What <paramref name="answer" /> reads as in no one's language: its text, its number, its ISO date, its duration such as "1h 30m", or its option's name among <paramref name="options" />; null when it holds none.</summary>
    public static string? ReadPlain(this IFieldAnswer answer, IEnumerable<INamed> options) =>
        answer.Text ?? answer.Number?.ToInvariantString() ?? answer.Date.ToIsoDate() ?? (answer.Seconds is { } seconds ? Duration.Write(seconds) : options.NameOf(answer.OptionId));

    /// <summary>The name of the one of <paramref name="items" /> with <paramref name="id" />; null when there is none.</summary>
    public static string? NameOf(this IEnumerable<INamed> items, long? id) => items.FirstOrDefault(item => item.Id == id)?.Name;
}
