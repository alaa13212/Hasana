using Amazon;
using Amazon.Runtime;
using Amazon.S3;
using Hasana.Infrastructure.Extensions;
using Microsoft.Extensions.Configuration;

namespace Hasana.Infrastructure.Attachments;

/// <summary>The S3-compatible bucket an install keeps attachment files in, and the clients that reach it and sign links to it.</summary>
internal sealed record S3StorageSettings(string Bucket, IAmazonS3 Client, IAmazonS3 LinkClient, bool IsLinkSecure)
{
    public const string BUCKET_KEY = "Hasana:S3:Bucket";
    public const string REGION_KEY = "Hasana:S3:Region";

    /// <summary>The address of a store other than AWS.</summary>
    public const string SERVICE_URL_KEY = "Hasana:S3:ServiceUrl";

    /// <summary>The address browsers reach the store at, when it is not the one Hasana uses.</summary>
    public const string PUBLIC_URL_KEY = "Hasana:S3:PublicUrl";

    public const string ACCESS_KEY_KEY = "Hasana:S3:AccessKey";
    public const string SECRET_KEY_KEY = "Hasana:S3:SecretKey";

    /// <summary>The region requests to a store of its own address are signed for when the install names none.</summary>
    private const string DEFAULT_REGION = "us-east-1";

    public static S3StorageSettings Read(IConfiguration configuration)
    {
        string bucket = configuration.RequireSetting(BUCKET_KEY);
        Uri? service = configuration.FindAddressSetting(SERVICE_URL_KEY);
        Uri? publicAddress = configuration.FindAddressSetting(PUBLIC_URL_KEY);
        string? region = configuration.FindSetting(REGION_KEY);
        if (service is null && region is null)
            throw new InvalidOperationException($"Set {REGION_KEY.ToEnvironmentName()}, or {SERVICE_URL_KEY.ToEnvironmentName()} for a store other than AWS.");

        AWSCredentials? keys = ReadKeys(configuration);
        IAmazonS3 client = Connect(keys, new Endpoint(service, region));
        Uri? linkAddress = publicAddress ?? service;
        return new S3StorageSettings(bucket, client, publicAddress is null ? client : Connect(keys, new Endpoint(publicAddress, region)), linkAddress?.Scheme != Uri.UriSchemeHttp);
    }

    /// <summary>The access key and secret; null when the install gives neither, so the host's own identity signs in.</summary>
    private static BasicAWSCredentials? ReadKeys(IConfiguration configuration)
    {
        if (configuration.FindSetting(ACCESS_KEY_KEY) is null && configuration.FindSetting(SECRET_KEY_KEY) is null)
            return null;

        return new BasicAWSCredentials(configuration.RequireSetting(ACCESS_KEY_KEY), configuration.RequireSetting(SECRET_KEY_KEY));
    }

    private static AmazonS3Client Connect(AWSCredentials? keys, Endpoint endpoint)
    {
        (Uri? address, string? region) = endpoint;
        AmazonS3Config config = new()
        {
            RequestChecksumCalculation = RequestChecksumCalculation.WHEN_REQUIRED,
            ResponseChecksumValidation = ResponseChecksumValidation.WHEN_REQUIRED,
        };
        if (address is null)
            config.RegionEndpoint = RegionEndpoint.GetBySystemName(region);
        else
        {
            config.ServiceURL = address.AbsoluteUri;
            config.ForcePathStyle = true;
            config.AuthenticationRegion = region ?? DEFAULT_REGION;
        }

        return keys is null ? new AmazonS3Client(config) : new AmazonS3Client(keys, config);
    }

    /// <summary>Where a client sends requests: a store of its own address, or a region of AWS.</summary>
    private readonly record struct Endpoint(Uri? Address, string? Region);
}
