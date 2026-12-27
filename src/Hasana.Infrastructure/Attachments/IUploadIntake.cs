using Hasana.Application.Refusals;
using Hasana.Domain.Attachments;

namespace Hasana.Infrastructure.Attachments;

/// <summary>Stores the bytes of files as they are uploaded.</summary>
internal interface IUploadIntake
{
    /// <summary>Where a file added now stands with the malware scanner.</summary>
    ScanState FirstScanState { get; }

    /// <summary>
    ///     Stores <paramref name="file" /> and answers what <paramref name="attach" />, which saves its attachment, does, deleting what was stored when that fails and saved no attachment; an upload no attachment holds for good is
    ///     deleted after a day. Refuses with <see cref="Refusal.AttachmentTooLarge" /> a file over its limit. Throws inside an open transaction.
    /// </summary>
    Task<T> StoreAsync<T>(FileIntake file, Func<StoredFile, Task<T>> attach, CancellationToken cancellationToken);

    /// <summary>
    ///     As <see cref="StoreAsync{T}(FileIntake, Func{StoredFile, Task{T}}, CancellationToken)" />, storing all <paramref name="files" /> before <paramref name="attach" /> runs and deleting all of them
    ///     when one of them or <paramref name="attach" /> fails.
    /// </summary>
    Task<T> StoreAsync<T>(IReadOnlyList<FileIntake> files, Func<IReadOnlyList<StoredFile>, Task<T>> attach, CancellationToken cancellationToken);

    /// <summary>Has <paramref name="added" />, a new file or link, scanned or, once nothing needs scanning, shrunk to a small copy.</summary>
    Task FollowUpAsync(Attachment added, CancellationToken cancellationToken);
}
