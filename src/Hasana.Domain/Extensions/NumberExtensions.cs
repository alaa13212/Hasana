using System.Globalization;

namespace Hasana.Domain.Extensions;

/// <summary>Numbers written and read as text.</summary>
public static class NumberExtensions
{
    private const string GROUPED_FORMAT = "#,##0.############################";

    /// <summary><paramref name="value" /> as <paramref name="culture" /> writes it, with a separator between thousands and as many decimals as it has.</summary>
    public static string ToGroupedString<TNumber>(this TNumber value, CultureInfo culture) where TNumber : IFormattable => value.ToString(GROUPED_FORMAT, culture);

    /// <summary><paramref name="value" /> in Western digits with no separators.</summary>
    public static string ToInvariantString<TNumber>(this TNumber value) where TNumber : IFormattable => value.ToString(null, CultureInfo.InvariantCulture);

    /// <summary>The number <paramref name="text" /> writes as <see cref="ToInvariantString{TNumber}" /> does.</summary>
    public static TNumber ParseInvariant<TNumber>(this string text) where TNumber : IParsable<TNumber> => TNumber.Parse(text, CultureInfo.InvariantCulture);
}
