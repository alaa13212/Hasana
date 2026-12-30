using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;

namespace Hasana.Domain.Extensions;

/// <summary>Numbers written as text, and read from such text or from what a person types.</summary>
public static partial class NumberExtensions
{
    private const int DIGIT_COUNT = 10;
    private const char ARABIC_INDIC_ZERO = '\u0660';
    private const char EASTERN_ARABIC_INDIC_ZERO = '\u06F0';
    private const char ARABIC_DECIMAL_SEPARATOR = '\u066B';
    private const string ARABIC_GROUP_SEPARATOR = "\u066C";
    private const string GROUP_SEPARATOR = ",";
    private const string GROUPED_FORMAT = "#,##0.############################";

    /// <summary><paramref name="value" /> as <paramref name="culture" /> writes it, with a separator between thousands and as many decimals as it has.</summary>
    public static string ToGroupedString<TNumber>(this TNumber value, CultureInfo culture) where TNumber : IFormattable => value.ToString(GROUPED_FORMAT, culture);

    /// <summary><paramref name="value" /> in Western digits with no separators.</summary>
    public static string ToInvariantString<TNumber>(this TNumber value) where TNumber : IFormattable => value.ToString(null, CultureInfo.InvariantCulture);

    /// <summary>The number <paramref name="text" /> writes as <see cref="ToInvariantString{TNumber}" /> does.</summary>
    public static TNumber ParseInvariant<TNumber>(this string text) where TNumber : IParsable<TNumber> => TNumber.Parse(text, CultureInfo.InvariantCulture);

    /// <summary>The number a person typed as <paramref name="text" />, in Western or Arabic digits, with or without separators between groups of three; null when it is no <typeparamref name="TNumber" />.</summary>
    public static TNumber? ReadTyped<TNumber>(this string text) where TNumber : struct, INumber<TNumber>
    {
        string western = text.ToWesternNumber().Replace(ARABIC_GROUP_SEPARATOR, GROUP_SEPARATOR, StringComparison.Ordinal);
        string ungrouped = InGroupsOfThree().IsMatch(western) ? western.Replace(GROUP_SEPARATOR, string.Empty, StringComparison.Ordinal) : western;
        return TNumber.TryParse(ungrouped, NumberStyles.Float, CultureInfo.InvariantCulture, out TNumber number) ? number : null;
    }

    /// <summary><paramref name="text" /> with Western digits and a decimal point in place of Arabic ones.</summary>
    public static string ToWesternNumber(this string text) => string.Concat(text.Select(character => character == ARABIC_DECIMAL_SEPARATOR ? '.' : character.ToWesternDigit()));

    /// <summary>The Western digit an Arabic digit stands for; any other character as it is.</summary>
    public static char ToWesternDigit(this char character) => character switch
    {
        >= ARABIC_INDIC_ZERO and < (char)(ARABIC_INDIC_ZERO + DIGIT_COUNT) => (char)('0' + (character - ARABIC_INDIC_ZERO)),
        >= EASTERN_ARABIC_INDIC_ZERO and < (char)(EASTERN_ARABIC_INDIC_ZERO + DIGIT_COUNT) => (char)('0' + (character - EASTERN_ARABIC_INDIC_ZERO)),
        _ => character,
    };

    [GeneratedRegex(@"^\s*[+-]?[1-9][0-9]{0,2}(?:" + GROUP_SEPARATOR + @"[0-9]{3})+(?:\.[0-9]*)?\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex InGroupsOfThree();
}
