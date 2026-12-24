using System.Collections.Concurrent;
using Hasana.Application.Attachments;
using Hasana.Domain.Attachments;
using Hasana.Domain.Extensions;
using Hasana.Domain.WizardRounds;
using Hasana.Infrastructure.Extensions;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.WizardRounds;

internal sealed class WizardFiles(IAttachmentStorage storage, TimeProvider clock, ILogger<WizardFiles> logger) : IWizardFiles, IDisposable
{
    /// <summary>The largest answers file read, which holds its round and up to as many words again for each question.</summary>
    private const int MAX_ANSWERS_BYTES = 10 * 1024 * 1024;

    /// <summary>How many characters of files are kept.</summary>
    private const int MAX_KEPT_LENGTH = 32 * 1024 * 1024;

    /// <summary>What a kept file takes besides its characters, in characters.</summary>
    private const int ENTRY_LENGTH = 128;

    /// <summary>How many files are read from the storage at a time.</summary>
    private const int MAX_READS = 4;

    /// <summary>How long the storage may take over one file.</summary>
    private static readonly TimeSpan READ_LIMIT = TimeSpan.FromSeconds(10);

    /// <summary>How long a page that goes on without a file waits for it.</summary>
    private static readonly TimeSpan FIND_LIMIT = TimeSpan.FromSeconds(3);

    /// <summary>How long a page goes on without a file after reading it failed.</summary>
    private static readonly TimeSpan FAILURE_KEPT = TimeSpan.FromSeconds(30);

    private readonly MemoryCache _kept = new(new MemoryCacheOptions { SizeLimit = MAX_KEPT_LENGTH });
    private readonly ConcurrentDictionary<string, Lazy<Task<StoredWizardFile>>> _underWay = new();
    private readonly SemaphoreSlim _reads = new(MAX_READS, MAX_READS);

    public void Dispose()
    {
        _kept.Dispose();
        _reads.Dispose();
    }

    public Task<StoredWizardFile> ReadAsync(Attachment attachment, CancellationToken cancellationToken)
    {
        string key = attachment.StorageKey!;
        if (_kept.TryGetValue(key, out StoredWizardFile? kept) && kept is not null)
            return Task.FromResult(kept);

        if (attachment.Size > MAX_ANSWERS_BYTES)
            return Task.FromResult(StoredWizardFile.TOO_LARGE);

        return _underWay.GetOrAdd(key, _ => new Lazy<Task<StoredWizardFile>>(() => ReadAndKeepAsync(attachment))).Value.WaitAsync(cancellationToken);
    }

    public async Task<StoredWizardFile?> FindAsync(Attachment attachment, CancellationToken cancellationToken)
    {
        string key = attachment.StorageKey!;
        if (!_kept.TryGetValue(key, out _) && _kept.TryGetValue(new FailedRead(key), out DateTimeOffset until) && clock.GetUtcNow() < until)
            return null;

        try
        {
            return await ReadAsync(attachment, cancellationToken).WaitAsync(FIND_LIMIT, clock, cancellationToken);
        }
        catch (Exception failure) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(failure, "Wizard rounds: attachment {AttachmentId} could not be read in time, so its task shows no round for it. Check that file storage answers.", attachment.Id);
            return null;
        }
    }

    /// <summary>What <paramref name="text" /> of <paramref name="size" /> bytes is; no round when it is over the limit for one.</summary>
    private static StoredWizardFile Read(string text, long size)
    {
        WizardFile file = WizardFileReader.Read(text);
        if (file.Answers is not null || size <= WizardRound.MAX_BYTES)
            return new StoredWizardFile(file, text);

        return file == WizardFile.NONE ? StoredWizardFile.UNREADABLE : StoredWizardFile.TOO_LARGE;
    }

    /// <summary>Reads <paramref name="attachment" /> once for everyone who waits for it, and keeps what it is, or for a moment that it failed.</summary>
    private async Task<StoredWizardFile> ReadAndKeepAsync(Attachment attachment)
    {
        await Task.Yield();
        await _reads.WaitAsync();
        try
        {
            using CancellationTokenSource limit = new(READ_LIMIT, clock);
            string? text = await ReadTextAsync(attachment, limit.Token).WaitAsync(limit.Token);
            StoredWizardFile read = text is null ? StoredWizardFile.UNREADABLE : Read(text, attachment.Size);
            _kept.Set(attachment.StorageKey!, read, new MemoryCacheEntryOptions { Size = ENTRY_LENGTH + read.Text.Length });
            return read;
        }
        catch
        {
            _kept.Set(new FailedRead(attachment.StorageKey!), clock.GetUtcNow() + FAILURE_KEPT, new MemoryCacheEntryOptions { Size = ENTRY_LENGTH, AbsoluteExpirationRelativeToNow = FAILURE_KEPT });
            throw;
        }
        finally
        {
            _underWay.TryRemove(attachment.StorageKey!, out _);
            _reads.Release();
        }
    }

    /// <summary>The text of the stored file; null when it is no text.</summary>
    private async Task<string?> ReadTextAsync(Attachment attachment, CancellationToken cancellationToken)
    {
        await using Stream content = await storage.OpenAsync(attachment.StorageKey!, cancellationToken)
                                     ?? throw new FileNotFoundException($"Wizard rounds: the content of attachment {attachment.Id} is missing from storage.");
        return (await content.ReadWithinAsync((int)attachment.Size, cancellationToken))?.ToText();
    }

    /// <summary>What the moment until which a file counts as failed is kept under.</summary>
    // ReSharper disable once NotAccessedPositionalProperty.Local -- comparing two keys reads it.
    private readonly record struct FailedRead(string StorageKey);
}
