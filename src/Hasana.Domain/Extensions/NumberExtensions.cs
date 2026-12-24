using System.Globalization;
using System.Numerics;

namespace Hasana.Domain.Extensions;

/// <summary>Numbers written in Western digits with no separators, whatever the culture, and read from such text or from what a person types.</summary>
public static class NumberExtensions
{
    private const int DIGIT_COUNT = 10;
    private const char ARABIC_INDIC_ZERO = '\u0660';
    private const char EASTERN_ARABIC_INDIC_ZERO = '\u06F0';
    private const char ARABIC_DECIMAL_SEPARATOR = '\u066B';

    /// <summary><paramref name="value" /> in Western digits with no separators.</summary>
    public static string ToInvariantString<TNumber>(this TNumber value) where TNumber : IFormattable => value.ToString(null, CultureInfo.InvariantCulture);

    /// <summary>The number <paramref name="text" /> writes as <see cref="ToInvariantString{TNumber}" /> does.</summary>
    public static TNumber ParseInvariant<TNumber>(this string text) where TNumber : IParsable<TNumber> => TNumber.Parse(text, CultureInfo.InvariantCulture);

    /// <summary>The number a person typed as <paramref name="text" />, in Western or Arabic digits with no separators between thousands; null when it is no <typeparamref name="TNumber" />.</summary>
    public static TNumber? ReadTyped<TNumber>(this string text) where TNumber : struct, INumber<TNumber>
    {
        string western = string.Concat(text.Select(character => character == ARABIC_DECIMAL_SEPARATOR ? '.' : character.ToWesternDigit()));
        return TNumber.TryParse(western, NumberStyles.Float, CultureInfo.InvariantCulture, out TNumber number) ? number : null;
    }

    /// <summary>The Western digit an Arabic digit stands for; any other character as it is.</summary>
    public static char ToWesternDigit(this char character) => character switch
    {
        >= ARABIC_INDIC_ZERO and < (char)(ARABIC_INDIC_ZERO + DIGIT_COUNT) => (char)('0' + (character - ARABIC_INDIC_ZERO)),
        >= EASTERN_ARABIC_INDIC_ZERO and < (char)(EASTERN_ARABIC_INDIC_ZERO + DIGIT_COUNT) => (char)('0' + (character - EASTERN_ARABIC_INDIC_ZERO)),
        _ => character,
    };
}
