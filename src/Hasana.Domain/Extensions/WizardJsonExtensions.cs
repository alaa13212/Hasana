using System.Text.Json;
using Hasana.Domain.WizardRounds;

namespace Hasana.Domain.Extensions;

/// <summary>Reads the parts of a file of the Decision Wizard, ending at one that is not of the kind the format asks for.</summary>
internal static class WizardJsonExtensions
{
    /// <summary>The part called <paramref name="name" />; null when there is none or it is null.</summary>
    public static JsonElement? PartOf(this JsonElement record, string name) =>
        record.ValueKind == JsonValueKind.Object && record.TryGetProperty(name, out JsonElement part) && part.ValueKind != JsonValueKind.Null ? part : null;

    /// <summary>The part called <paramref name="name" /> when it is of <paramref name="kind" />; null otherwise.</summary>
    public static JsonElement? PartOf(this JsonElement record, string name, JsonValueKind kind) => record.PartOf(name) is { } part && part.ValueKind == kind ? part : null;

    /// <summary>The words called <paramref name="name" />; null when there are none.</summary>
    public static string? WordsOf(this JsonElement record, string name) => record.PartOf(name) is { } part ? part.ReadWords() : null;

    /// <summary>As <see cref="WordsOf" />, null when they are blank too.</summary>
    public static string? FilledWordsOf(this JsonElement record, string name) => record.WordsOf(name) is { } words && !string.IsNullOrWhiteSpace(words) ? words : null;

    /// <summary>Whether <paramref name="record" /> says exactly <paramref name="words" /> under <paramref name="name" />.</summary>
    public static bool Says(this JsonElement record, string name, string words) => record.PartOf(name, JsonValueKind.String) is { } part && part.ValueEquals(words);

    /// <summary>The flag called <paramref name="name" />, <paramref name="isUsual" /> when there is none.</summary>
    public static bool FlagOf(this JsonElement record, string name, bool isUsual) => record.PartOf(name) is { } part
        ? part.ValueKind is JsonValueKind.True or JsonValueKind.False ? part.GetBoolean() : throw Wrong()
        : isUsual;

    /// <summary>The number called <paramref name="name" />; null when there is none that can be counted with.</summary>
    public static decimal? NumberOf(this JsonElement record, string name) =>
        record.PartOf(name, JsonValueKind.Number) is { } part && part.TryGetDecimal(out decimal number) ? number : null;

    /// <summary>The items of the list called <paramref name="name" />; none when there is no list.</summary>
    public static IReadOnlyList<JsonElement> ListOf(this JsonElement record, string name) => record.PartOf(name) is { } part
        ? part.ValueKind == JsonValueKind.Array ? part.EnumerateArray().ToList() : throw Wrong()
        : [];

    /// <summary>The text of <paramref name="part" />.</summary>
    public static string ReadWords(this JsonElement part)
    {
        if (part.ValueKind != JsonValueKind.String)
            throw Wrong();

        try
        {
            string words = part.GetString()!;
            return words.Contains('\0') ? throw Wrong() : words;
        }
        catch (InvalidOperationException)
        {
            throw Wrong();
        }
    }

    public static WizardFileException Wrong() => new(new WizardProblem(WizardProblemKind.WrongPart));
}
