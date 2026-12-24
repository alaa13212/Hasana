using Hasana.Server.Client.Browser;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IBrowserClipboard" /> that records what was copied.</summary>
internal sealed class StubBrowserClipboard : IBrowserClipboard
{
    /// <summary>Whether the browser blocks copying.</summary>
    public bool IsBlocked { get; set; }

    /// <summary>The texts copied, in order.</summary>
    public List<string> Copied { get; } = new();

    /// <summary>The links copied last.</summary>
    public IReadOnlyList<CopiedLink> Links { get; private set; } = [];

    public Task<bool> CopyAsync(string text)
    {
        Copied.Add(text);
        return Task.FromResult(!IsBlocked);
    }

    public Task<bool> CopyLinksAsync(IReadOnlyList<CopiedLink> links)
    {
        Links = links;
        return Task.FromResult(!IsBlocked);
    }
}
