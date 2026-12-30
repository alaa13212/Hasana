using System.Globalization;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Localisation;
using Humanizer;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Formatting;

internal sealed class Formatter(TimeProvider clock, IStringLocalizer<Strings> localizer) : IFormatter
{
    /// <summary>How far from now a moment is still counted in days.</summary>
    private const int DAYS_BEFORE_MONTHS = 28;

    /// <summary>How far from now a moment is still counted in months.</summary>
    private const int DAYS_BEFORE_YEARS = 345;

    /// <summary>How the number of a file's size is written, before its unit.</summary>
    private const string SIZE_NUMBER = "0.#";

    private const double DAYS_IN_MONTH = 29.5;
    private const int DAYS_IN_YEAR = 365;

    /// <summary>How near to now a moment reads as now.</summary>
    private static readonly TimeSpan NOW_WITHIN = TimeSpan.FromMilliseconds(500);

    public string RelativeTime(DateTimeOffset at)
    {
        TimeSpan ahead = at - clock.GetUtcNow();
        TimeSpan distance = ahead.Duration();
        if (distance < NOW_WITHIN)
            return localizer["MomentNow"];

        (MomentUnit unit, int count) = Count(distance);
        return localizer[$"Moment{unit}{(ahead > TimeSpan.Zero ? "Ahead" : "Ago")}".PluralKey(count), count.ToString(CultureInfo.CurrentCulture)];
    }

    public string BrowserDate(DateTimeOffset at) => DayOf(at).ToDayAndMonth(DayOf(clock.GetUtcNow()));

    public string BrowserTime(DateTimeOffset at) => $"{BrowserDate(at)} {InBrowser(at).ToString("t", CultureInfo.CurrentCulture)}";

    public string FileSize(long bytes) => ByteSize.FromBytes(bytes).ToString(bytes == 0 ? $"{SIZE_NUMBER} {ByteSize.ByteSymbol}" : SIZE_NUMBER, CultureInfo.CurrentCulture);

    private static (MomentUnit Unit, int Count) Count(TimeSpan distance) => distance switch
    {
        { TotalMinutes: < 1 } => (MomentUnit.Seconds, Math.Max(1, distance.Seconds)),
        { TotalHours: < 1 } => (MomentUnit.Minutes, distance.Minutes),
        { TotalDays: < 1 } => (MomentUnit.Hours, distance.Hours),
        { Days: < DAYS_BEFORE_MONTHS } => (MomentUnit.Days, distance.Days),
        { Days: < DAYS_BEFORE_YEARS } => (MomentUnit.Months, Math.Max(1, (int)(distance.Days / DAYS_IN_MONTH))),
        _ => (MomentUnit.Years, Math.Max(1, distance.Days / DAYS_IN_YEAR)),
    };

    private DateOnly DayOf(DateTimeOffset at) => DateOnly.FromDateTime(InBrowser(at).DateTime);

    private DateTimeOffset InBrowser(DateTimeOffset at) => TimeZoneInfo.ConvertTime(at, clock.LocalTimeZone);
}
