using System.Globalization;
using Hasana.Server.Client.Extensions;
using Humanizer;

namespace Hasana.Server.Client.Formatting;

internal sealed class Formatter(TimeProvider clock) : IFormatter
{
    public string RelativeTime(DateTimeOffset at) => at.Humanize(clock.GetUtcNow(), CultureInfo.CurrentUICulture);

    public string BrowserDate(DateTimeOffset at) => DayOf(at).ToDayAndMonth(DayOf(clock.GetUtcNow()));

    public string BrowserTime(DateTimeOffset at) => $"{BrowserDate(at)} {InBrowser(at).ToString("t", CultureInfo.CurrentCulture)}";

    public string FileSize(long bytes) => ByteSize.FromBytes(bytes).ToString("0.#", CultureInfo.CurrentCulture);

    private DateOnly DayOf(DateTimeOffset at) => DateOnly.FromDateTime(InBrowser(at).DateTime);

    private DateTimeOffset InBrowser(DateTimeOffset at) => TimeZoneInfo.ConvertTime(at, clock.LocalTimeZone);
}
