namespace Hasana.Server.Client.Reading;

/// <summary>Reads what a person is likely to open next, so that it shows at once when they do.</summary>
public interface IReadingAhead
{
    /// <summary>Reads what opening <paramref name="address" /> shows, such as <c>/projects/7?task=12</c>, unless that is kept already. One that is only pointed at is left out while others are being read; one that is pressed never is.</summary>
    void Begin(string address, bool isPressed);

    /// <summary>Reads the pages everybody uses, one after another, once the app has been open for a while.</summary>
    Task BeginUsualAsync();
}
