using Hasana.Application.Attachments;
using Hasana.Domain.Attachments;

namespace Hasana.Infrastructure.Attachments;

/// <summary>Adds files together with what else their adding changes.</summary>
internal interface IAttachmentAdding
{
    /// <summary>
    ///     As <see cref="IAttachmentContentService.AddAsync" />, running <paramref name="follow" /> on the added attachment, its task loaded, within the change that adds it; a
    ///     change made again runs it again on the same stored content, and one that fails leaves none.
    /// </summary>
    Task<long> AddAsync(NewAttachment file, Func<Attachment, Task> follow, CancellationToken cancellationToken);

    /// <summary>Refuses unless the caller may add a file to <paramref name="place" />.</summary>
    Task RequireAsync(AttachmentPlace place, CancellationToken cancellationToken);

    /// <summary>Attaches <paramref name="file" />, which <see cref="IUploadIntake" /> stored, to <paramref name="place" /> and answers its id; joins an open transaction.</summary>
    Task<long> AttachAsync(AttachmentPlace place, StoredFile file, CancellationToken cancellationToken);
}
