using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>The words for an enum value, read from <see cref="Strings" />.</summary>
public static class EnumStringExtensions
{
    /// <summary>The key of <paramref name="value" />'s words in <see cref="Strings" />: its type's name then its own, such as RefusalShortPassword.</summary>
    public static string KeyOf<TEnum>(TEnum value) where TEnum : struct, Enum => typeof(TEnum).Name + value;

    /// <summary><paramref name="value" />'s words in the interface language.</summary>
    public static string Name<TEnum>(this IStringLocalizer<Strings> localizer, TEnum value) where TEnum : struct, Enum => localizer[KeyOf(value)];

    /// <summary>A team's own word for <paramref name="value" />, or <paramref name="value" />'s words where it named none.</summary>
    public static string Name<TEnum>(this IStringLocalizer<Strings> localizer, TEnum value, string? teamWord) where TEnum : struct, Enum =>
        localizer.WordOr(teamWord, KeyOf(value));

    /// <summary>A team's own word, or the words of <paramref name="key" /> where it named none.</summary>
    public static string WordOr(this IStringLocalizer<Strings> localizer, string? teamWord, string key) => teamWord is { Length: > 0 } ? teamWord : localizer[key];
}
