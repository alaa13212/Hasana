namespace Hasana.Domain.Extensions;

/// <summary>The plural forms words take beside a count.</summary>
public static class PluralForms
{
    /// <summary>The CLDR plural category Arabic gives <paramref name="count" />, Zero, One, Two, Few, Many or Other, which English words only need to tell apart at one.</summary>
    public static string PluralForm(this int count) => count switch
    {
        0 => "Zero",
        1 => "One",
        2 => "Two",
        _ when count % 100 is >= 3 and <= 10 => "Few",
        _ when count % 100 >= 11 => "Many",
        _ => "Other",
    };
}
