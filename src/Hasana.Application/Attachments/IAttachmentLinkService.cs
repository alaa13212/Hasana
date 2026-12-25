using Hasana.Application.Refusals;

namespace Hasana.Application.Attachments;

/// <summary>Makes and opens links that give a file to whoever holds them, for <see cref="AttachmentDownload.LINK_LIFETIME" />; on the server only.</summary>
public interface IAttachmentLinkService
{
    /// <summary>
    ///     A link to the file of an attachment on a task the caller may read, on its comments and rounds too. Refuses with <see cref="Refusal.UnknownAttachment" />, for an
    ///     attachment that is itself a link too, or with <see cref="Refusal.AttachmentBlocked" />.
    /// </summary>
    Task<AttachmentLink> CreateAsync(long attachmentId, CancellationToken cancellationToken);

    /// <summary>The file that a link with <paramref name="token" /> to Hasana itself gives, to be saved; null when Hasana made no such link, it is over, the file is blocked, or the file, its task or its comment is Deleted.</summary>
    Task<AttachmentContent?> OpenAsync(string token, CancellationToken cancellationToken);
}
