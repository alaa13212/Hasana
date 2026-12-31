using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Browser;

/// <summary>Files the person picked, pasted or dropped, which the browser sends to the server without reading them into the app.</summary>
public interface IBrowserFiles
{
    /// <summary>How long the script for picked files may take to load before it counts as not loaded.</summary>
    static readonly TimeSpan LOAD_LIMIT = TimeSpan.FromSeconds(10);

    /// <summary>Lets the person choose files in <paramref name="source" />, a file input, right after a press.</summary>
    Task OpenAsync(ElementReference source);

    /// <summary>Sends the files picked in <paramref name="source" />, a file input, one after another, and forgets them; once <paramref name="cancellationToken" /> is cancelled the one on its way and those after it are not sent. Answers <see cref="SentFile.UNNAMED" /> alone when the browser could not send at all.</summary>
    Task<IReadOnlyList<SentFile>> SendAsync(ElementReference source, FileDestination destination, CancellationToken cancellationToken);

    /// <summary>Takes the files picked in <paramref name="source" />, a file input, off it without sending them, and answers what stands for them: <see cref="SentFile.UNNAMED" /> alone.</summary>
    Task<IReadOnlyList<SentFile>> DropAsync(ElementReference source);

    /// <summary>Takes the files picked in <paramref name="source" />, a file input, off it and keeps each until <see cref="SendOfferedAsync" /> sends it; null, with the files still picked, when the browser could not in time.</summary>
    Task<IReadOnlyList<OfferedFile>?> TakeAsync(ElementReference source);

    /// <summary>Sends a <paramref name="file" />, telling <paramref name="sent" /> how many percent of it were sent, and forgets it.</summary>
    Task<SentFile> SendOfferedAsync(FileToSend file, Action<int> sent);

    /// <summary>
    ///     Runs <paramref name="dropped" /> with files dropped from the computer on the element with <paramref name="areaId" />, which are kept as <see cref="TakeAsync" />
    ///     keeps them, until the answer is disposed. An editor, a dialog or another such element inside it takes its own.
    /// </summary>
    Task<IAsyncDisposable> WatchDropsAsync(string areaId, Func<IReadOnlyList<OfferedFile>, Task> dropped);
}
