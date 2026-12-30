using Hasana.Application.Refusals;

namespace Hasana.Application.Attachments;

/// <summary>Takes in and gives out the bytes of files, over the addresses of <see cref="AttachmentRoutes" />.</summary>
public interface IAttachmentContentService
{
    /// <summary>
    ///     Stores a file and attaches it where its place says: as <see cref="IAttachmentService.AddLinkAsync" /> allows, to an unposted
    ///     comment on a task the caller reads, to an unsent review request on a task the caller may change, or to unsent answers to an open Form that asks for files. The id of the attachment.
    /// </summary>
    /// <exception cref="RefusedException">The file is over the attachment size limit, the caller has too many unsent files, or the place does not take it from the caller.</exception>
    Task<long> AddAsync(NewAttachment file, CancellationToken cancellationToken);

    /// <summary>
    ///     The file of the attachment with <paramref name="attachmentId" />, to be saved whatever its kind when
    ///     <paramref name="isDownload" />; null when the caller may read none by that id or it is not ready.
    /// </summary>
    Task<AttachmentContent?> OpenAsync(long attachmentId, bool isDownload, CancellationToken cancellationToken);

    /// <summary>The small copy of the picture of the attachment with <paramref name="attachmentId" />; null when the caller may read none by that id or it has none.</summary>
    Task<AttachmentContent?> OpenSmallCopyAsync(long attachmentId, CancellationToken cancellationToken);
}
