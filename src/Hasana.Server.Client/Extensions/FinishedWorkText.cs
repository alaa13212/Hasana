using Hasana.Application.ActivityGrids;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>Finished work in words.</summary>
public static class FinishedWorkText
{
    /// <summary>How much was finished, such as "6 finished".</summary>
    public static LocalizedString FinishedWorkTotal(this IStringLocalizer<Strings> localizer, int total) => localizer["FinishedWorkTotal".PluralKey(total), total];

    /// <summary>How much private work was finished, such as "2 private items".</summary>
    public static LocalizedString PrivateFinishedWork(this IStringLocalizer<Strings> localizer, int count) => localizer["FinishedWorkPrivate".PluralKey(count), count];

    /// <summary>What <paramref name="day" /> holds, such as "Thursday 24 December 2026: 6 finished (4 tasks closed, 2 private items)"; <paramref name="work" /> is null for a day with none.</summary>
    public static string FinishedWorkOn(this IStringLocalizer<Strings> localizer, DateOnly day, ActivityGridDay? work)
    {
        if (work is null)
            return localizer["FinishedWorkQuietDay", day.ToWeekdayAndWholeDate()];

        LocalizedString split = localizer.ListOfWords(work.Counts.Select(count => localizer.WordsOf(count).Value));
        return localizer["FinishedWorkDay", day.ToWeekdayAndWholeDate(), localizer.FinishedWorkTotal(work.Total), split];
    }

    private static LocalizedString WordsOf(this IStringLocalizer<Strings> localizer, FinishedWorkCount count) => count.Kind is { } kind
        ? localizer[$"{nameof(FinishedWorkKind)}{kind}".PluralKey(count.Count), count.Count]
        : localizer.PrivateFinishedWork(count.Count);
}
