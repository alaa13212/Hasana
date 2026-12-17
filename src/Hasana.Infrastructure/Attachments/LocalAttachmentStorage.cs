using Hasana.Application.Attachments;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Attachments;

/// <summary>Keeps each file on local disk, named by its key, in a folder per first two characters of the key.</summary>
internal sealed class LocalAttachmentStorage(AttachmentStorageSettings settings) : IAttachmentStorage
{
    private const int BUFFER_SIZE = 81_920;
    private const string KEY_FORMAT = "N";
    private const string PARTIAL_EXTENSION = ".part";

    public async Task SaveAsync(string key, Stream content, CancellationToken cancellationToken)
    {
        string path = PathOf(key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string partial = path + PARTIAL_EXTENSION;
        try
        {
            await using (FileStream file = new(partial, FileMode.Create, FileAccess.Write, FileShare.None, BUFFER_SIZE, true))
                await content.CopyToAsync(file, cancellationToken);

            File.Move(partial, path);
        }
        finally
        {
            File.Delete(partial);
        }
    }

    public Task<Stream?> OpenAsync(string key, CancellationToken cancellationToken)
    {
        string path = PathOf(key);
        Stream? content = File.Exists(path) ? new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, BUFFER_SIZE, true) : null;
        return Task.FromResult(content);
    }

    public async Task<AttachmentSource?> FindAsync(AttachmentDownload download, CancellationToken cancellationToken) =>
        await OpenAsync(download.Key, cancellationToken) is { } content ? new AttachmentSource(content, null) : null;

    public Task DeleteAsync(string key, CancellationToken cancellationToken)
    {
        string path = PathOf(key);
        foreach (string kept in new[] { path, path + PARTIAL_EXTENSION }.Where(File.Exists))
            File.Delete(kept);

        return Task.CompletedTask;
    }

    private string PathOf(string key)
    {
        if (!Guid.TryParseExact(key, KEY_FORMAT, out _))
            throw new ArgumentException("A storage key is 32 hexadecimal digits.", nameof(key));

        return Path.Combine(settings.Folder, key.ToStoredPath());
    }
}
