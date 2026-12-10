namespace Hasana.Server.Client.Browser;

/// <summary>The browser's clipboard.</summary>
public interface IBrowserClipboard
{
    /// <summary>Puts <paramref name="text" /> on the clipboard; false when the browser blocks it.</summary>
    Task<bool> CopyAsync(string text);
}
