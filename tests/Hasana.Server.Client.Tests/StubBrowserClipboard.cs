using Hasana.Server.Client.Browser;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IBrowserClipboard" /> that records what was copied.</summary>
internal sealed class StubBrowserClipboard : IBrowserClipboard
{
    private readonly Dictionary<string, Func<string, Task>> _lineWatchers = new();

    /// <summary>Whether the browser blocks copying.</summary>
    public bool IsBlocked { get; set; }

    /// <summary>Whether the browser never answers whether it copied a text.</summary>
    public bool IsSilent { get; set; }

    /// <summary>The texts copied, in order.</summary>
    public List<string> Copied { get; } = new();

    /// <summary>The links copied last.</summary>
    public IReadOnlyList<CopiedLink> Links { get; private set; } = [];

    public Task<bool> CopyAsync(string text)
    {
        Copied.Add(text);
        return IsSilent ? new TaskCompletionSource<bool>().Task : Task.FromResult(!IsBlocked);
    }

    public Task<bool> CopyLinksAsync(IReadOnlyList<CopiedLink> links)
    {
        Links = links;
        return Task.FromResult(!IsBlocked);
    }

    public Task<IAsyncDisposable> WatchLinesAsync(string elementId, Func<string, Task> pasted)
    {
        _lineWatchers[elementId] = pasted;
        return Task.FromResult<IAsyncDisposable>(new StopWatching(() => _lineWatchers.Remove(elementId)));
    }

    /// <summary>Pastes <paramref name="lines" /> into the empty text box with <paramref name="elementId" />.</summary>
    public Task PasteLinesAsync(string elementId, string lines) => _lineWatchers[elementId](lines);
}
