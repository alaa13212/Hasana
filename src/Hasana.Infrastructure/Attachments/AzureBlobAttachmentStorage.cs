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

    /// <summary>How long a key that signs links for the host's identity is asked for.</summary>
    private static readonly TimeSpan DELEGATION_LIFETIME = TimeSpan.FromHours(6);

    private UserDelegationKey? _delegation;

    public async Task SaveAsync(string key, Stream content, CancellationToken cancellationToken) =>
        await BlobOf(key).UploadAsync(content, true, cancellationToken);

    public async Task<Stream?> OpenAsync(string key, CancellationToken cancellationToken) =>
        await UnlessMissingAsync(BlobOf(key).OpenReadAsync(cancellationToken: cancellationToken));

    public async Task<AttachmentSourceBase?> FindAsync(AttachmentDownload download, CancellationToken cancellationToken)
    {
        BlobClient blob = BlobOf(download.Key);
        if (await UnlessMissingAsync(blob.GetPropertiesAsync(cancellationToken: cancellationToken)) is null)
            return null;

        BlobSasBuilder link = new(BlobSasPermissions.Read, clock.GetUtcNow().Add(AttachmentDownload.LINK_LIFETIME))
        {
            BlobContainerName = blob.BlobContainerName,
            BlobName = blob.Name,
            Resource = BLOB_RESOURCE,
            ContentType = download.ContentType,
            ContentDisposition = download.Disposition,
            CacheControl = AttachmentDownload.CACHE_CONTROL,
        };
        if (blob.CanGenerateSasUri)
            return new AttachmentSignedLink(settings.ToPublic(blob.GenerateSasUri(link)));

        BlobUriBuilder address = new(blob.Uri) { Sas = link.ToSasQueryParameters(await GetDelegationAsync(cancellationToken), blob.AccountName) };
        return new AttachmentSignedLink(settings.ToPublic(address.ToUri()));
    }

    public async Task DeleteAsync(string key, CancellationToken cancellationToken) =>
        await UnlessMissingAsync(BlobOf(key).DeleteAsync(cancellationToken: cancellationToken));

    /// <summary>What <paramref name="asked" /> answers; null when there is no such blob.</summary>
    private static async Task<T?> UnlessMissingAsync<T>(Task<T> asked) where T : class
    {
        try
        {
            return await asked;
        }
        catch (RequestFailedException missing) when (missing.ErrorCode == BlobErrorCode.BlobNotFound)
        {
            return null;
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
