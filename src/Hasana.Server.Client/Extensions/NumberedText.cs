using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

internal static class NumberedText
{
    /// <summary>The words under <paramref name="key" />, with <paramref name="number" /> after them; null for the words alone.</summary>
    public static LocalizedString Numbered(this IStringLocalizer<Strings> localizer, string key, int? number) => number is { } one ? localizer["WizardNumbered", localizer[key], one] : localizer[key];

    /// <summary>The place of <paramref name="item" /> itself among <paramref name="alike" />, counting from 1; null when it is the only one.</summary>
    public static int? NumberOf<TItem>(this IEnumerable<TItem> alike, TItem item) where TItem : class
    {
        List<TItem> all = alike.ToList();
        return all.Count > 1 ? all.FindIndex(other => ReferenceEquals(other, item)) + 1 : null;
    }
}
