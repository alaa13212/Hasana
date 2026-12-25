namespace Hasana.Application.Attachments;

/// <summary>Keeps the content of files under opaque keys.</summary>
public interface IAttachmentStorage
{
    /// <summary>Keeps everything <paramref name="content" /> reads under <paramref name="key" />, in place of what was kept there, or nothing when reading or writing fails.</summary>
    Task SaveAsync(string key, Stream content, CancellationToken cancellationToken);

    /// <summary>The content kept under <paramref name="key" />, in a stream that can seek; null when there is none.</summary>
    Task<Stream?> OpenAsync(string key, CancellationToken cancellationToken);

    /// <summary>Where the file <paramref name="download" /> names is read from; null when there is none.</summary>
    Task<AttachmentSourceBase?> FindAsync(AttachmentDownload download, CancellationToken cancellationToken);

    /// <summary>Forgets the content kept under <paramref name="key" />, if any.</summary>
    Task DeleteAsync(string key, CancellationToken cancellationToken);
}
