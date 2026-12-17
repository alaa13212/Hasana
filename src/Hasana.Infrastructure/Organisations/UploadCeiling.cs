using Hasana.Infrastructure.Extensions;
using Microsoft.Extensions.Configuration;

namespace Hasana.Infrastructure.Organisations;

/// <summary>The install's upload ceiling: the largest attachment size limit an organisation may set, in megabytes.</summary>
internal sealed record UploadCeiling(int Megabytes)
{
    /// <summary>The install configuration key, set in the environment as <c>Hasana__UploadCeilingMegabytes</c>.</summary>
    public const string KEY = "Hasana:UploadCeilingMegabytes";

    public const int DEFAULT_MEGABYTES = 100;

    public static UploadCeiling Read(IConfiguration configuration)
    {
        int megabytes = configuration.GetValue(KEY, DEFAULT_MEGABYTES);
        if (megabytes <= 0)
            throw new InvalidOperationException($"Set {KEY.ToEnvironmentName()} to a whole number of megabytes of at least 1, not {configuration[KEY]}.");

        return new UploadCeiling(megabytes);
    }
}
