using System.Net;
using Amazon.S3;
using Amazon.S3.Model;
using Amazon.S3.Transfer;
using Hasana.Application.Attachments;
using Hasana.Infrastructure.Extensions;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Attachments;

/// <summary>Keeps each file in an S3-compatible bucket and hands out signed links to it.</summary>
internal sealed class S3AttachmentStorage(S3StorageSettings settings, TimeProvider clock, ILogger<S3AttachmentStorage> logger) : IAttachmentStorage
{
    private const string NO_SUCH_KEY = "NoSuchKey";
    private const string ACCESS_DENIED = "AccessDenied";
    private const string TEMPORARY_FILE_PREFIX = "hasana-";
    private const int BUFFER_SIZE = 81_920;
    private const string NOT_STORED = "private, no-store";

    public async Task SaveAsync(string key, Stream content, CancellationToken cancellationToken)
    {
        using TransferUtility transfer = new(settings.Client);
        TransferUtilityUploadRequest upload = new() { BucketName = settings.Bucket, Key = key.ToStoredPath(), InputStream = content, AutoCloseStream = false };
        await transfer.UploadAsync(upload, cancellationToken);
    }

    public async Task<Stream?> OpenAsync(string key, CancellationToken cancellationToken)
    {
        using GetObjectResponse? found = await GetAsync(new GetObjectRequest { BucketName = settings.Bucket, Key = key.ToStoredPath() }, cancellationToken);
        if (found is null)
            return null;

        string path = Path.Combine(Path.GetTempPath(), TEMPORARY_FILE_PREFIX + Path.GetRandomFileName());
        FileStream copy = new(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, BUFFER_SIZE, FileOptions.Asynchronous | FileOptions.DeleteOnClose);
        try
        {
            await found.ResponseStream.CopyToAsync(copy, cancellationToken);
        }
        catch
        {
            await copy.DisposeAsync();
            throw;
        }

        copy.Position = 0;
        return copy;
    }

    public async Task<AttachmentSource?> FindAsync(AttachmentDownload download, CancellationToken cancellationToken)
    {
        string path = download.Key.ToStoredPath();
        try
        {
            using GetObjectResponse? found = await GetAsync(new GetObjectRequest { BucketName = settings.Bucket, Key = path, ByteRange = new ByteRange(0, 0) }, cancellationToken);
            if (found is null)
                return null;
        }
        catch (AmazonS3Exception empty) when (empty.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable)
        {
            logger.LogDebug("Attachment storage: object {Key} in bucket {Bucket} is empty.", path, settings.Bucket);
        }

        GetPreSignedUrlRequest request = new()
        {
            BucketName = settings.Bucket,
            Key = path,
            Expires = clock.GetUtcNow().Add(AttachmentDownload.LINK_LIFETIME).UtcDateTime,
            Protocol = settings.IsLinkSecure ? Protocol.HTTPS : Protocol.HTTP,
            ResponseHeaderOverrides = new ResponseHeaderOverrides
            {
                ContentType = download.ContentType,
                ContentDisposition = download.Disposition,
                CacheControl = NOT_STORED,
            },
        };
        return new AttachmentSource(null, new Uri(await settings.LinkClient.GetPreSignedURLAsync(request)));
    }

    public Task DeleteAsync(string key, CancellationToken cancellationToken) =>
        settings.Client.DeleteObjectAsync(settings.Bucket, key.ToStoredPath(), cancellationToken);

    /// <summary>
    ///     The object asked for; null when there is none. A store asked without the right to list the bucket refuses a missing object
    ///     instead of naming it missing, so a refusal is null too.
    /// </summary>
    private async Task<GetObjectResponse?> GetAsync(GetObjectRequest request, CancellationToken cancellationToken)
    {
        try
        {
            return await settings.Client.GetObjectAsync(request, cancellationToken);
        }
        catch (AmazonS3Exception missing) when (missing.ErrorCode == NO_SUCH_KEY)
        {
            return null;
        }
        catch (AmazonS3Exception refused) when (refused.ErrorCode == ACCESS_DENIED)
        {
            logger.LogWarning(refused, "Attachment storage: reading {Key} from bucket {Bucket} was refused; it is treated as not there. If the file exists, check the read right.", request.Key, request.BucketName);
            return null;
        }
    }
}
