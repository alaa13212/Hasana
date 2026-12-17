using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Azure.Storage.Sas;
using Hasana.Application.Attachments;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Attachments;

/// <summary>Keeps each file in an Azure Blob container and hands out signed links to it.</summary>
internal sealed class AzureBlobAttachmentStorage(AzureBlobStorageSettings settings, TimeProvider clock) : IAttachmentStorage
{
    private const string BLOB_RESOURCE = "b";
    private const string NOT_STORED = "private, no-store";

    /// <summary>How long a key that signs links for the host's identity is asked for.</summary>
    private static readonly TimeSpan DELEGATION_LIFETIME = TimeSpan.FromHours(6);

    private UserDelegationKey? _delegation;

    public async Task SaveAsync(string key, Stream content, CancellationToken cancellationToken) =>
        await BlobOf(key).UploadAsync(content, true, cancellationToken);

    public async Task<Stream?> OpenAsync(string key, CancellationToken cancellationToken)
    {
        try
        {
            return await BlobOf(key).OpenReadAsync(cancellationToken: cancellationToken);
        }
        catch (RequestFailedException missing) when (missing.ErrorCode == BlobErrorCode.BlobNotFound)
        {
            return null;
        }
    }

    public async Task<AttachmentSource?> FindAsync(AttachmentDownload download, CancellationToken cancellationToken)
    {
        BlobClient blob = BlobOf(download.Key);
        try
        {
            await blob.GetPropertiesAsync(cancellationToken: cancellationToken);
        }
        catch (RequestFailedException missing) when (missing.ErrorCode == BlobErrorCode.BlobNotFound)
        {
            return null;
        }

        BlobSasBuilder link = new(BlobSasPermissions.Read, clock.GetUtcNow().Add(AttachmentDownload.LINK_LIFETIME))
        {
            BlobContainerName = blob.BlobContainerName,
            BlobName = blob.Name,
            Resource = BLOB_RESOURCE,
            ContentType = download.ContentType,
            ContentDisposition = download.Disposition,
            CacheControl = NOT_STORED,
        };
        if (blob.CanGenerateSasUri)
            return new AttachmentSource(null, blob.GenerateSasUri(link));

        BlobUriBuilder address = new(blob.Uri) { Sas = link.ToSasQueryParameters(await GetDelegationAsync(cancellationToken), blob.AccountName) };
        return new AttachmentSource(null, address.ToUri());
    }

    public async Task DeleteAsync(string key, CancellationToken cancellationToken)
    {
        try
        {
            await BlobOf(key).DeleteAsync(cancellationToken: cancellationToken);
        }
        catch (RequestFailedException missing) when (missing.ErrorCode == BlobErrorCode.BlobNotFound)
        {
        }
    }

    private BlobClient BlobOf(string key) => settings.Container.GetBlobClient(key.ToStoredPath());

    /// <summary>A key of the host's identity that outlasts a link signed now.</summary>
    private async Task<UserDelegationKey> GetDelegationAsync(CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        if (_delegation is { } held && held.SignedExpiresOn > now + AttachmentDownload.LINK_LIFETIME)
            return held;

        _delegation = await settings.Account.GetUserDelegationKeyAsync(null, now + DELEGATION_LIFETIME, cancellationToken);
        return _delegation;
    }
}
