using Hasana.Application.Refusals;
using Hasana.Domain.Attachments;

namespace Hasana.Infrastructure.Attachments;

/// <summary>Limits the files a person has uploaded and not sent, those being received included.</summary>
internal interface IUnsentUploads
{
    /// <summary>
    ///     Counts the files of <paramref name="batch" /> as being received and answers the keys to store them under, whose content is deleted after a day unless an attachment holds it for good or a draft has it. Counts nothing for a batch of nobody. Refuses with
    ///     <see cref="Refusal.TooManyUnsentFiles" /> when their person would have over <see cref="Attachment.MAX_UNSENT" /> unsent files or over <see cref="Attachment.MAX_UNSENT_SIZE_LIMITS" /> times the size limit.
    /// </summary>
    Task<IReadOnlyList<string>> BeginAsync(UploadBatch batch, CancellationToken cancellationToken);

    /// <summary>Counts the files under <paramref name="keys" /> as being received no more, logging a failure to do so.</summary>
    Task EndAsync(IReadOnlyList<string> keys);
}
