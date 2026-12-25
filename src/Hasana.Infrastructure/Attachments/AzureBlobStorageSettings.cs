using Azure.Identity;
using Azure.Storage.Blobs;
using Hasana.Infrastructure.Extensions;
using Microsoft.Extensions.Configuration;

namespace Hasana.Infrastructure.Attachments;

/// <summary>The Azure Blob container an install keeps attachment files in, and the account it lies in.</summary>
internal sealed record AzureBlobStorageSettings(BlobServiceClient Account, BlobContainerClient Container)
{
    public const string CONTAINER_KEY = "Hasana:AzureBlob:Container";
    public const string CONNECTION_STRING_KEY = "Hasana:AzureBlob:ConnectionString";

    /// <summary>The account's blob address, for signing in with the host's own identity.</summary>
    public const string ACCOUNT_URL_KEY = "Hasana:AzureBlob:AccountUrl";

    /// <summary>The address browsers reach the account's blobs at, when it is not the one Hasana uses.</summary>
    public const string PUBLIC_URL_KEY = "Hasana:AzureBlob:PublicUrl";

    private Uri? PublicAddress { get; init; }

    public static AzureBlobStorageSettings Read(IConfiguration configuration)
    {
        string container = configuration.RequireSetting(CONTAINER_KEY);
        BlobServiceClient account = Connect(configuration);
        return new AzureBlobStorageSettings(account, account.GetBlobContainerClient(container)) { PublicAddress = configuration.FindAddressSetting(PUBLIC_URL_KEY) };
    }

    /// <summary><paramref name="link" /> to a blob of the account, at the address browsers reach it.</summary>
    public Uri ToPublic(Uri link) =>
        PublicAddress is null ? link : new Uri(PublicAddress.AbsoluteUri.TrimEnd('/') + link.AbsoluteUri[Account.Uri.AbsoluteUri.TrimEnd('/').Length..]);

    private static BlobServiceClient Connect(IConfiguration configuration)
    {
        if (configuration.FindSetting(CONNECTION_STRING_KEY) is not { } connectionString)
        {
            Uri address = configuration.FindAddressSetting(ACCOUNT_URL_KEY)
                          ?? throw new InvalidOperationException($"Set {CONNECTION_STRING_KEY.ToEnvironmentName()}, or {ACCOUNT_URL_KEY.ToEnvironmentName()} to sign in with the host's identity.");
            if (address.Scheme != Uri.UriSchemeHttps)
                throw new InvalidOperationException($"Set {ACCOUNT_URL_KEY.ToEnvironmentName()} to an https address, not {address}.");

            return new BlobServiceClient(address, new DefaultAzureCredential());
        }

        BlobServiceClient account;
        try
        {
            account = new BlobServiceClient(connectionString);
        }
        catch (Exception invalid) when (invalid is FormatException or ArgumentException or InvalidOperationException)
        {
            throw new InvalidOperationException($"Set {CONNECTION_STRING_KEY.ToEnvironmentName()} to an Azure Storage connection string.", invalid);
        }

        return account.CanGenerateAccountSasUri
            ? account
            : throw new InvalidOperationException($"Set {CONNECTION_STRING_KEY.ToEnvironmentName()} to a connection string with the account key, which signs download links.");
    }
}
