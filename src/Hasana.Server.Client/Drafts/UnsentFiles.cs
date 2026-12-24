using Hasana.Application.Attachments;
using Hasana.Application.Refusals;
using Hasana.Domain.Attachments;

namespace Hasana.Server.Client.Drafts;

/// <summary>The files a person uploaded for something not sent yet: where their scans stand, and forgetting one.</summary>
internal sealed class UnsentFiles(IAttachmentService attachments)
{
    private IReadOnlyDictionary<long, ScanState> _blocked = new Dictionary<long, ScanState>();

    /// <summary>Why the file with <paramref name="attachmentId" /> cannot be opened, as last read; null when it can.</summary>
    public ScanState? BlockOf(long attachmentId) => _blocked.TryGetValue(attachmentId, out ScanState scan) ? scan : null;

    /// <summary>Reads which of the files with <paramref name="attachmentIds" /> are not scanned yet or found infected.</summary>
    public async Task ReadScansAsync(IEnumerable<long> attachmentIds)
    {
        long[] ids = attachmentIds.ToArray();
        if (ids.Length > 0)
            _blocked = await attachments.GetBlockedAsync(ids, CancellationToken.None);
    }

    /// <summary>Forgets the file with <paramref name="attachmentId" />, which may be gone already.</summary>
    public async Task ForgetAsync(long attachmentId)
    {
        try
        {
            await attachments.RemoveAsync(attachmentId, CancellationToken.None);
        }
        catch (RefusedException)
        {
        }
    }
}
