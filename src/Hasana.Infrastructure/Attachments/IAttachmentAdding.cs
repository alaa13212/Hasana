using Hasana.Application.Attachments;
using Hasana.Domain.Attachments;

namespace Hasana.Infrastructure.Attachments;

/// <summary>Adds a file together with what else its adding changes.</summary>
internal interface IAttachmentAdding
{
    /// <summary>
    ///     As <see cref="IAttachmentContentService.AddAsync" />, running <paramref name="follow" /> on the added attachment, its task loaded, within the change that adds it; a
    ///     change made again runs it again on the same stored content, and one that fails leaves none.
    /// </summary>
    Task<long> AddAsync(NewAttachment file, Func<Attachment, Task> follow, CancellationToken cancellationToken);
}
