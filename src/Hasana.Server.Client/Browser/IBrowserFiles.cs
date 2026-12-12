using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Browser;

/// <summary>Files the person picked or pasted, which the browser sends to the server without reading them into the app.</summary>
public interface IBrowserFiles
{
    /// <summary>
    ///     Sends the files picked in <paramref name="source" />, a file input, or last pasted into it, a text box, one after another,
    ///     and forgets them.
    /// </summary>
    Task<IReadOnlyList<SentFile>> SendAsync(ElementReference source, FileDestination destination);
}
