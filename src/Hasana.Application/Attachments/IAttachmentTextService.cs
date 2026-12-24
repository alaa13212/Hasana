using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Attachments;

[RemoteService]
public interface IAttachmentTextService
{
    /// <summary>The text of the file with <paramref name="attachmentId" />, for whoever may open it.</summary>
    /// <exception cref="RefusedException">The caller may open no text file by that id now.</exception>
    Task<AttachmentText> GetTextAsync(long attachmentId, CancellationToken cancellationToken);
}
