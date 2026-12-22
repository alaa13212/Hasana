using System.Globalization;
using Hasana.Application.MyWork;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>What a person owes on a task, in words.</summary>
public static class OwedText
{
    /// <summary><paramref name="owed" /> without its date, such as "Review you owe" or "2 decisions you owe".</summary>
    public static LocalizedString Owed(this IStringLocalizer<Strings> localizer, OwedOfKind owed) =>
        localizer[EnumStringExtensions.KeyOf(owed.Kind).PluralKey(owed.Count), owed.Count.ToString(CultureInfo.CurrentCulture)];
}
