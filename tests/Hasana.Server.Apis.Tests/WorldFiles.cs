using Hasana.Application.Attachments;

namespace Hasana.Server.Apis.Tests;

/// <summary>Keeps each file with the files that <paramref name="files" /> finds for the calling test.</summary>
internal sealed class WorldFiles(Func<InMemoryAttachmentStorage> files) : IAttachmentStorage
{
    public Task SaveAsync(string key, Stream content, CancellationToken cancellationToken) => files().SaveAsync(key, content, cancellationToken);

    public Task<Stream?> OpenAsync(string key, CancellationToken cancellationToken) => files().OpenAsync(key, cancellationToken);

    public Task<AttachmentSourceBase?> FindAsync(AttachmentDownload download, CancellationToken cancellationToken) => files().FindAsync(download, cancellationToken);

    public Task DeleteAsync(string key, CancellationToken cancellationToken) => files().DeleteAsync(key, cancellationToken);
}
