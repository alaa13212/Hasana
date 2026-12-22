using System.Globalization;
using Hasana.Domain.Extensions;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>Words for how a task repeats.</summary>
public static class RepeatText
{
    /// <summary>The words that tell <paramref name="repeat" />, such as "Every 2 weeks on Monday, Friday".</summary>
    public static string Describe(this IStringLocalizer<Strings> localizer, RepeatPattern repeat) => repeat.Kind switch
    {
        RepeatKind.WorkingDays => localizer["RepeatEveryWorkingDay"],
        RepeatKind.Weekly => localizer["RepeatWithDays", localizer.Every(RepeatUnit.Week, 1), DayNames(repeat.Weekdays).Isolated()],
        RepeatKind.Monthly => localizer.Every(RepeatUnit.Month, repeat.Interval),
        RepeatKind.MonthlyWeekday => localizer["RepeatOnSameWeekday", localizer.Every(RepeatUnit.Month, repeat.Interval)],
        RepeatKind.Yearly => localizer.Every(RepeatUnit.Year, 1),
        RepeatKind.AfterCompletion => localizer["RepeatAfterCompletion", repeat.Interval],
        _ when repeat.Unit == RepeatUnit.Week => localizer["RepeatWithDays", localizer.Every(RepeatUnit.Week, repeat.Interval), DayNames(repeat.Weekdays).Isolated()],
        _ => localizer.Every(repeat.Unit, repeat.Interval),
    };

    private static LocalizedString Every(this IStringLocalizer<Strings> localizer, RepeatUnit unit, int interval) =>
        interval == 1 ? localizer[$"RepeatEvery{unit}"] : localizer[$"RepeatEveryN{unit}s", interval];

    private static string DayNames(IEnumerable<DayOfWeek> days) =>
        string.Join(", ", days.Select(CultureInfo.CurrentCulture.DateTimeFormat.GetDayName));
}
