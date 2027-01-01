using Azure.Storage.Blobs;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Hasana.Infrastructure.Attachments;
using Microsoft.Extensions.Configuration;
using Testcontainers.Azurite;

namespace Hasana.Server.Apis.Tests;

/// <summary>One S3-compatible store and one Azure Blob emulator for the tests of <see cref="ObjectStorageCollection" />, each with a private bucket or container.</summary>
public sealed class ObjectStorageContainers : IAsyncLifetime
{
    /// <summary>The name of the bucket and of the container.</summary>
    private const string BUCKET_NAME = "hasana";

    private const string ACCESS_KEY = "hasana-test";
    private const string SECRET_KEY = "hasana-test-secret";
    private const int S3_PORT = 8333;

    private readonly IContainer _s3 = new ContainerBuilder("chrislusf/seaweedfs:4.58")
        .WithEnvironment("AWS_ACCESS_KEY_ID", ACCESS_KEY)
        .WithEnvironment("AWS_SECRET_ACCESS_KEY", SECRET_KEY)
        .WithCommand("server", "-s3", "-dir=/data")
        .WithCreateParameterModifier(TestContainers.RunInit)
        .WithPortBinding(S3_PORT, true)
        .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request => request.ForPort(S3_PORT).ForPath("/healthz")))
        .Build();

    private readonly AzuriteContainer _azurite = new AzuriteBuilder("mcr.microsoft.com/azure-storage/azurite:3.35.0")
        .WithCommand("--skipApiVersionCheck")
        .WithCreateParameterModifier(TestContainers.RunInit)
        .Build();

    /// <summary>Ends once both stores take files, which every test waits for first.</summary>
    public Task Ready { get; private set; } = Task.CompletedTask;

    /// <summary>The install configuration that keeps files in the S3-compatible store.</summary>
    public IReadOnlyDictionary<string, string?> S3 => new Dictionary<string, string?>
    {
        [AttachmentStorageSettings.KIND_KEY] = "s3",
        [S3StorageSettings.BUCKET_KEY] = BUCKET_NAME,
        [S3StorageSettings.SERVICE_URL_KEY] = $"http://{_s3.Hostname}:{_s3.GetMappedPublicPort(S3_PORT)}",
        [S3StorageSettings.ACCESS_KEY_KEY] = ACCESS_KEY,
        [S3StorageSettings.SECRET_KEY_KEY] = SECRET_KEY,
    };

    /// <summary>The install configuration that keeps files in Azure Blob.</summary>
    public IReadOnlyDictionary<string, string?> AzureBlob => new Dictionary<string, string?>
    {
        [AttachmentStorageSettings.KIND_KEY] = "azureblob",
        [AzureBlobStorageSettings.CONTAINER_KEY] = BUCKET_NAME,
        [AzureBlobStorageSettings.CONNECTION_STRING_KEY] = _azurite.GetConnectionString(),
    };

    public static IConfiguration Configuration(IReadOnlyDictionary<string, string?> settings) => new ConfigurationBuilder().AddInMemoryCollection(settings).Build();

    /// <summary>Starts the stores without waiting for them, as xUnit would queue the tests that use them, which take seconds each, behind all others.</summary>
    public ValueTask InitializeAsync()
    {
        Ready = StartAsync();
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync() => await Task.WhenAll(_s3.DisposeAsync().AsTask(), _azurite.DisposeAsync().AsTask());

    private async Task StartAsync()
    {
        await Task.WhenAll(_s3.StartAsync(), _azurite.StartAsync());
        S3StorageSettings bucket = S3StorageSettings.Read(Configuration(S3));
        await bucket.Client.PutBucketAsync(BUCKET_NAME);
        await new BlobContainerClient(_azurite.GetConnectionString(), BUCKET_NAME).CreateAsync();
    }
}
