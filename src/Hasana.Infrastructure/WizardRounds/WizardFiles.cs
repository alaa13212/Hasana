using Hasana.Application.Attachments;
using Hasana.Domain.Attachments;
using Hasana.Domain.Extensions;
using Hasana.Domain.WizardRounds;
using Hasana.Infrastructure.Extensions;
using Microsoft.Extensions.Caching.Memory;

namespace Hasana.Infrastructure.WizardRounds;

internal sealed class WizardFiles(IAttachmentStorage storage, TimeProvider clock) : IWizardFiles, IDisposable
{
    /// <summary>The largest answers file read, which holds its round and up to as many words again for each question.</summary>
    private const int MAX_ANSWERS_BYTES = 10 * 1024 * 1024;

    /// <summary>How many characters of files are kept.</summary>
    private const int MAX_KEPT_LENGTH = 32 * 1024 * 1024;

    /// <summary>What a kept file takes besides its characters, in characters.</summary>
    private const int ENTRY_LENGTH = 128;

    /// <summary>How long the storage may take over one file.</summary>
    private static readonly TimeSpan READ_LIMIT = TimeSpan.FromSeconds(10);

    private readonly MemoryCache _kept = new(new MemoryCacheOptions { SizeLimit = MAX_KEPT_LENGTH });

    public void Dispose() => _kept.Dispose();

    public async Task<StoredWizardFile> ReadAsync(Attachment attachment, CancellationToken cancellationToken)
    {
        string key = attachment.StorageKey!;
        if (_kept.TryGetValue(key, out StoredWizardFile? kept) && kept is not null)
            return kept;

        if (attachment.Size > MAX_ANSWERS_BYTES)
            return StoredWizardFile.UNREADABLE;

        string? text = await ReadTextAsync(attachment, cancellationToken).WaitAsync(READ_LIMIT, clock, cancellationToken);
        StoredWizardFile read = text is null ? StoredWizardFile.UNREADABLE : Read(text, attachment.Size);
        _kept.Set(key, read, new MemoryCacheEntryOptions { Size = ENTRY_LENGTH + read.Text.Length });
        return read;
    }

    /// <summary>What <paramref name="text" /> of <paramref name="size" /> bytes is; no round when it is over the limit for one.</summary>
    private static StoredWizardFile Read(string text, long size)
    {
        WizardFile file = WizardFileReader.Read(text);
        return file.Answers is null && size > WizardRound.MAX_BYTES ? StoredWizardFile.UNREADABLE : new StoredWizardFile(file, text);
    }

    /// <summary>The text of the stored file; null when it is no text.</summary>
    private async Task<string?> ReadTextAsync(Attachment attachment, CancellationToken cancellationToken)
    {
        await using Stream content = await storage.OpenAsync(attachment.StorageKey!, cancellationToken)
                                     ?? throw new FileNotFoundException($"Wizard rounds: the content of attachment {attachment.Id} is missing from storage.");
        return (await content.ReadWithinAsync((int)attachment.Size, cancellationToken))?.ToText();
    }
}
