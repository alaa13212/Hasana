using System.Collections.Concurrent;
using Hasana.Application.Attachments;

namespace Hasana.Server.Apis.Tests;

/// <summary>Keeps attached files in memory in place of a disk.</summary>
public sealed class InMemoryAttachmentStorage : IAttachmentStorage
{
    private readonly ConcurrentDictionary<string, byte[]> _files = new();
    private readonly CancellationTokenSource _end = new();
    private int _opens;
    private int _longestBuffer;

    /// <summary>The keys something is kept under.</summary>
    public IReadOnlyCollection<string> Keys => _files.Keys.ToList();

    /// <summary>How many of the next deletes fail.</summary>
    public int FailingDeletes { get; set; }

    /// <summary>How many of the next deletes are taken and never answered.</summary>
    public int SilentDeletes { get; set; }

    /// <summary>Whether saving content fails.</summary>
    public bool IsFailingSaves { get; set; }

    /// <summary>How many more saves succeed before every later one fails; null for no end.</summary>
    public int? SavesLeft { get; set; }

    /// <summary>Whether it takes a request for content and never answers it.</summary>
    public bool IsSilent { get; set; }

    /// <summary>The key a request for whose content is taken and not answered until it is cancelled; null for none.</summary>
    public string? SilentKey { get; set; }

    /// <summary>The key whose content opens and then never answers a read, cancelled or not; null for none.</summary>
    public string? SilentReadKey { get; set; }

    /// <summary>How many reads were never answered.</summary>
    public int SilentReads { get; private set; }

    /// <summary>Whether a request for content fails.</summary>
    public bool IsFailing { get; set; }

    /// <summary>How many times content was asked for.</summary>
    public int Opens => _opens;

    /// <summary>The longest buffer that content was read into, in bytes.</summary>
    public int LongestBuffer => _longestBuffer;

    /// <summary>Whether content is kept under <paramref name="key" />.</summary>
    public bool Contains(string key) => _files.ContainsKey(key);

    /// <summary>Gives up every request for content that is not answered yet.</summary>
    public void End() => _end.Cancel();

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
        if (IsSilent)
            return new TaskCompletionSource<Stream?>().Task.WaitAsync(_end.Token);
        if (key == SilentKey)
            return new TaskCompletionSource<Stream?>().Task.WaitAsync(cancellationToken);

        return Task.FromResult<Stream?>(_files.TryGetValue(key, out byte[]? content) ? new WatchedStream(content, this) { IsSilent = key == SilentReadKey } : null);
    }

    public async Task<AttachmentSourceBase?> FindAsync(AttachmentDownload download, CancellationToken cancellationToken) =>
        await OpenAsync(download.Key, cancellationToken) is { } content ? new AttachmentStream(content) : null;

    public Task DeleteAsync(string key, CancellationToken cancellationToken)
    {
        if (FailingDeletes > 0)
        {
            FailingDeletes--;
            throw new IOException("Delete failed.");
        }

        if (SilentDeletes > 0)
        {
            SilentDeletes--;
            return new TaskCompletionSource().Task.WaitAsync(_end.Token);
        }

        _files.TryRemove(key, out _);
        return Task.CompletedTask;
    }

    /// <summary>Kept content that notes the buffers it is read into.</summary>
    private sealed class WatchedStream(byte[] content, InMemoryAttachmentStorage storage) : MemoryStream(content, false)
    {
        public bool IsSilent { get; init; }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            storage._longestBuffer = Math.Max(storage._longestBuffer, buffer.Length);
            if (!IsSilent)
                return base.ReadAsync(buffer, cancellationToken);

            storage.SilentReads++;
            return new ValueTask<int>(new TaskCompletionSource<int>().Task.WaitAsync(storage._end.Token));
        }
    }
}
