namespace Hasana.Server.Client.Browser;

/// <summary>The browser's clipboard.</summary>
public interface IBrowserClipboard
{
    /// <summary>Puts <paramref name="text" /> on the clipboard; false when the browser blocks it.</summary>
    Task<bool> CopyAsync(string text);

    /// <summary>
    ///     Puts <paramref name="links" /> on the clipboard, one a line, each a link where links can be pasted and its name then its address elsewhere; false
    ///     when the browser blocks it.
    /// </summary>
    Task<bool> CopyLinksAsync(IReadOnlyList<CopiedLink> links);
}
