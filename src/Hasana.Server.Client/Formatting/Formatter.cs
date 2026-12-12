using System.Globalization;
using Humanizer;

namespace Hasana.Server.Client.Formatting;

internal sealed class Formatter(TimeProvider clock) : IFormatter
{
    public string RelativeTime(DateTimeOffset at) => at.Humanize(clock.GetUtcNow(), CultureInfo.CurrentUICulture);

    public string BrowserTime(DateTimeOffset at) => TimeZoneInfo.ConvertTime(at, clock.LocalTimeZone).ToString("g", CultureInfo.CurrentCulture);

    public string FileSize(long bytes) => ByteSize.FromBytes(bytes).ToString("0.#", CultureInfo.CurrentCulture);
}
