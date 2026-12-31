using Hasana.Application.Refusals;
using Hasana.Domain.Attachments;
using Hasana.RemoteService;

namespace Hasana.Application.Attachments;

[RemoteService]
public interface IAttachmentService
{
    /// <summary>The largest file that may be attached now, in bytes.</summary>
    Task<long> GetSizeLimitAsync(CancellationToken cancellationToken);

    /// <summary>Of the attachments with <paramref name="attachmentIds" /> the caller may read, those that are not ready, with where each stands.</summary>
    Task<IReadOnlyDictionary<long, ScanState>> GetBlockedAsync(long[] attachmentIds, CancellationToken cancellationToken);

    /// <summary>The files the Attachment viewer moves through from the attachment with <paramref name="attachmentId" />, as far as the caller may read them.</summary>
    /// <exception cref="RefusedException">The caller reads no file by that id.</exception>
    Task<AttachmentRun> GetRunAsync(long attachmentId, CancellationToken cancellationToken);

    /// <summary>
    ///     Attaches a link to a task or a waiting round of one of its reviews, for whoever may change it, or to a project as a Key resource,
    ///     for whoever works on the owning team's projects; the id of the attachment. One for an Expected deliverable hands that over.
    /// </summary>
    /// <exception cref="RefusedException">The address is not http or https, or the place does not take it from the caller.</exception>
    Task<long> AddLinkAsync(NewLinkForm form, CancellationToken cancellationToken);

    /// <summary>Takes an attachment off, which makes an Expected deliverable handed over as it missing again, for whoever may add one to the same place, for a comment's its author, or for a Wizard round's answers file whoever finished it and workspace admins; a workspace admin restores it within 30 days, but nobody a file of a Private note.</summary>
    /// <exception cref="RefusedException">The caller reads no such attachment, or may not take it off, or it is handed over on a closed task.</exception>
    Task RemoveAsync(long attachmentId, CancellationToken cancellationToken);
}
