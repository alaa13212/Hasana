namespace Hasana.Server.Client.Browser;

/// <summary>The appearance this browser shows Hasana in.</summary>
public interface IBrowserAppearance
{
    /// <summary>Raised after another appearance was picked.</summary>
    event EventHandler? Changed;

    /// <summary>The appearance picked in this browser; the device's when none was.</summary>
    Task<Appearance> ReadAsync();

    /// <summary>Shows Hasana in <paramref name="appearance" /> at once and from now on in this browser.</summary>
    Task ChooseAsync(Appearance appearance);
}
