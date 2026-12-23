namespace Hasana.Server.Client.Formatting;

/// <summary>Turns values into the words and numbers a screen shows, in the interface language.</summary>
public interface IFormatter
{
    /// <summary>How long before or after now <paramref name="at" /> falls, such as "3 hours ago", read against the injected clock.</summary>
    string RelativeTime(DateTimeOffset at);

    /// <summary>The date of <paramref name="at" /> in the browser's time zone, with its year when that is not the current one.</summary>
    string BrowserDate(DateTimeOffset at);

    /// <summary>The date and time of <paramref name="at" /> in the browser's time zone, with its year when that is not the current one.</summary>
    string BrowserTime(DateTimeOffset at);

    /// <summary>A size in the largest unit that fits, counted in 1024s, such as "1.5 MB".</summary>
    string FileSize(long bytes);
}
