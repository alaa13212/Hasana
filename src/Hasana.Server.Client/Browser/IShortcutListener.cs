namespace Hasana.Server.Client.Browser;

/// <summary>The keyboard being listened to for Shortcuts, until it is disposed.</summary>
public interface IShortcutListener : IAsyncDisposable
{
    /// <summary>Whether the keyboard is a Mac's.</summary>
    bool IsMac { get; }

    /// <summary>Hears plain letters, signs and Shift pressed twice, or leaves them alone.</summary>
    Task TurnLettersAsync(bool isOn);
}
