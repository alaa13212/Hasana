using System.Collections.Concurrent;
using Hasana.Application.Attachments;

namespace Hasana.Server.Apis.Tests;

/// <summary>Keeps attached files in memory in place of a disk.</summary>
public sealed class InMemoryAttachmentStorage : IAttachmentStorage
{
    private readonly ConcurrentDictionary<string, byte[]> _files = new();
    private int _opens;

    /// <summary>The keys something is kept under.</summary>
    public IReadOnlyCollection<string> Keys => _files.Keys.ToList();

    /// <summary>Whether saving content fails.</summary>
    public bool IsFailingSaves { get; set; }

    /// <summary>How many more saves succeed before every later one fails; null for no end.</summary>
    public int? SavesLeft { get; set; }

    /// <summary>Whether a request for content fails.</summary>
    public bool IsFailing { get; set; }

    /// <summary>How many times content was asked for.</summary>
    public int Opens => _opens;

    /// <summary>Whether content is kept under <paramref name="key" />.</summary>
    public bool Contains(string key) => _files.ContainsKey(key);

    public async Task SaveAsync(string key, Stream content, CancellationToken cancellationToken)
    {
        if (IsFailingSaves || SavesLeft-- <= 0)
            throw new IOException("Save failed.");

        using MemoryStream copy = new();
        await content.CopyToAsync(copy, cancellationToken);
        _files[key] = copy.ToArray();
    }

    public Task<Stream?> OpenAsync(string key, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _opens);
        if (IsFailing)
            throw new IOException("Open failed.");

        return Task.FromResult<Stream?>(_files.TryGetValue(key, out byte[]? content) ? new MemoryStream(content, false) : null);
    }

    public async Task<AttachmentSourceBase?> FindAsync(AttachmentDownload download, CancellationToken cancellationToken) =>
        await OpenAsync(download.Key, cancellationToken) is { } content ? new AttachmentStream(content) : null;

    public Task DeleteAsync(string key, CancellationToken cancellationToken)
    {
        _files.TryRemove(key, out _);
        return Task.CompletedTask;
    }
}
