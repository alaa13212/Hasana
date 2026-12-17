using Hasana.Application.Refusals;

namespace Hasana.Application.Attachments;

/// <summary>Takes in and gives out the bytes of files, over the addresses of <see cref="AttachmentRoutes" />.</summary>
public interface IAttachmentContentService
{
    /// <summary>
    ///     Stores a file and attaches it: to a task or a waiting round of one of its reviews for whoever may change it, or to a comment
    ///     the caller, who reads the task, has not posted yet. The id of the attachment.
    /// </summary>
    /// <exception cref="RefusedException">The file is over the attachment size limit, or the place does not take it from the caller.</exception>
    Task<long> AddAsync(NewAttachment file, CancellationToken cancellationToken);

    /// <summary>The file of the attachment with <paramref name="attachmentId" />; null when the caller may read none by that id or it is not ready.</summary>
    Task<AttachmentContent?> OpenAsync(long attachmentId, CancellationToken cancellationToken);
}
