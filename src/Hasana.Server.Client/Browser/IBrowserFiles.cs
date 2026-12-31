using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Browser;

/// <summary>Files the person picked, pasted or dropped, which the browser sends to the server without reading them into the app.</summary>
public interface IBrowserFiles
{
    /// <summary>Sends the files picked in <paramref name="source" />, a file input, one after another, and forgets them; once <paramref name="cancellationToken" /> is cancelled the one on its way and those after it are not sent.</summary>
    Task<IReadOnlyList<SentFile>> SendAsync(ElementReference source, FileDestination destination, CancellationToken cancellationToken);

    /// <summary>Sends a <paramref name="file" />, telling <paramref name="sent" /> how many percent of it were sent, and forgets it.</summary>
    Task<SentFile> SendOfferedAsync(FileToSend file, Action<int> sent);
}
