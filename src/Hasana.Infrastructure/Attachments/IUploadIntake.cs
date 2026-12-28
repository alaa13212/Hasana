using Hasana.Application.Refusals;
using Hasana.Domain.Attachments;

namespace Hasana.Infrastructure.Attachments;

/// <summary>Stores the bytes of files as they are uploaded.</summary>
internal interface IUploadIntake
{
    /// <summary>Where a file added now stands with the malware scanner.</summary>
    ScanState FirstScanState { get; }

    /// <summary>
    ///     Stores all files of <paramref name="batch" /> and answers what <paramref name="attach" />, which saves their attachments, does, deleting all of them when one or <paramref name="attach" /> fails and saved no
    ///     attachment; an upload no attachment holds for good is deleted after a day. Refuses with <see cref="Refusal.AttachmentTooLarge" /> a file over its limit, and with
    ///     <see cref="Refusal.TooManyUnsentFiles" /> files that make too many unsent ones of their person, storing nothing. Throws inside an open transaction.
    /// </summary>
    Task<T> StoreAsync<T>(UploadBatch batch, Func<IReadOnlyList<StoredFile>, Task<T>> attach, CancellationToken cancellationToken);

    /// <summary>Has <paramref name="added" />, a new file or link, scanned or, once nothing needs scanning, shrunk to a small copy.</summary>
    Task FollowUpAsync(Attachment added, CancellationToken cancellationToken);
}
