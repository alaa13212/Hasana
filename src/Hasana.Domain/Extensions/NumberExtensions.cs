using System.Globalization;

namespace Hasana.Domain.Extensions;

/// <summary>Numbers written and read in Western digits with no separators, whatever the culture.</summary>
public static class NumberExtensions
{
    /// <summary><paramref name="value" /> in Western digits with no separators.</summary>
    public static string ToInvariantString<TNumber>(this TNumber value) where TNumber : IFormattable => value.ToString(null, CultureInfo.InvariantCulture);

    /// <summary>The number <paramref name="text" /> writes as <see cref="ToInvariantString{TNumber}" /> does.</summary>
    public static TNumber ParseInvariant<TNumber>(this string text) where TNumber : IParsable<TNumber> => TNumber.Parse(text, CultureInfo.InvariantCulture);
}
