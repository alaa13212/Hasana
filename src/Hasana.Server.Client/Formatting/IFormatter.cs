namespace Hasana.Server.Client.Formatting;

/// <summary>Turns values into the words and numbers a screen shows, in the interface language.</summary>
public interface IFormatter
{
    /// <summary>How long before or after now <paramref name="at" /> falls, such as "3 hours ago", read against the injected clock.</summary>
    string RelativeTime(DateTimeOffset at);

    /// <summary>The date and time of <paramref name="at" /> in the browser's time zone.</summary>
    string BrowserTime(DateTimeOffset at);
}
