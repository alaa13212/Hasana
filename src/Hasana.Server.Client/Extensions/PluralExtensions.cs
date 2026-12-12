namespace Hasana.Server.Client.Extensions;

/// <summary>Words that change with a count.</summary>
public static class PluralExtensions
{
    /// <summary>
    ///     The key of the words for <paramref name="count" /> things: <paramref name="key" /> then the CLDR plural category Arabic
    ///     gives the count, Zero, One, Two, Few, Many or Other, which English words only need to tell apart at one.
    /// </summary>
    public static string PluralKey(this string key, int count) => key + FormOf(count);

    private static string FormOf(int count) => count switch
    {
        0 => "Zero",
        1 => "One",
        2 => "Two",
        _ when count % 100 is >= 3 and <= 10 => "Few",
        _ when count % 100 >= 11 => "Many",
        _ => "Other",
    };
}
