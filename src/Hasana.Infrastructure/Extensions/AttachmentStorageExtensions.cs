using Hasana.Application.Attachments;
using Hasana.Domain.Attachments;
using Hasana.Domain.Extensions;

namespace Hasana.Infrastructure.Extensions;

internal static class AttachmentStorageExtensions
{
    /// <summary>
    ///     The content of <paramref name="attachment" />; null when it is over the size recorded for it. Ends with <paramref name="cancellationToken" />
    ///     even when the storage never answers, and throws <see cref="FileNotFoundException" /> when the storage has no such content.
    /// </summary>
    public static Task<byte[]?> ReadContentAsync(this IAttachmentStorage storage, Attachment attachment, CancellationToken cancellationToken) =>
        Task.Run(() => ReadStoredAsync(storage, attachment, cancellationToken), cancellationToken).WaitAsync(cancellationToken);

    /// <summary>
    ///     The file of <paramref name="attachment" />, served as <paramref name="media" /> says; an SVG that shows is read through Hasana, never by a signed link.
    ///     Null when the storage has none.
    /// </summary>
    public static async Task<AttachmentContent?> FindContentAsync(this IAttachmentStorage storage, Attachment attachment, AttachmentMedia media, CancellationToken cancellationToken)
    {
        string disposition = attachment.Name.ToContentDisposition(media.Display);
        AttachmentSourceBase? source = media is { IsSvg: true, Display: AttachmentDisplay.Image }
            ? await storage.OpenAsync(attachment.StorageKey!, cancellationToken) is { } content ? new AttachmentStream(content) : null
            : await storage.FindAsync(new AttachmentDownload(attachment.StorageKey!, media.ContentType, disposition), cancellationToken);
        return source is null ? null : new AttachmentContent(media, disposition, source);
    }

    private static async Task<byte[]?> ReadStoredAsync(IAttachmentStorage storage, Attachment attachment, CancellationToken cancellationToken)
    {
        await using Stream content = await storage.OpenAsync(attachment.StorageKey!, cancellationToken)
                                     ?? throw new FileNotFoundException($"The content of attachment {attachment.Id} is missing from storage.");
        return await content.ReadWithinAsync((int)attachment.Size, cancellationToken);
    }
}
