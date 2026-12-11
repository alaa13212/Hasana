using Microsoft.Extensions.Configuration;

namespace Hasana.Server.Apis.LiveUpdates;

/// <summary>The install configuration of live updates: the optional Redis address that lets several web containers share them.</summary>
/// <param name="RedisAddress">The Redis server's address, such as <c>redis:6379</c>; null keeps updates inside each container.</param>
internal sealed record LiveUpdateSettings(string? RedisAddress)
{
    /// <summary>The configuration key of the Redis address, set as <c>Hasana__Redis</c>.</summary>
    public const string REDIS_KEY = "Hasana:Redis";

    public static LiveUpdateSettings Read(IConfiguration configuration)
    {
        string? address = configuration[REDIS_KEY];
        return new LiveUpdateSettings(string.IsNullOrWhiteSpace(address) ? null : address.Trim());
    }
}
