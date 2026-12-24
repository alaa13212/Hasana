using System.Globalization;
using System.Resources;

namespace Hasana.Server.Client.Localisation;

/// <summary>The words of <see cref="Strings" /> in English, whatever the interface's language.</summary>
public static class EnglishStrings
{
    private static readonly ResourceManager WORDS = new(typeof(Strings));

    /// <summary>The English words of <paramref name="key" />.</summary>
    public static string Of(string key) => WORDS.GetString(key, CultureInfo.InvariantCulture) ?? key;
}
