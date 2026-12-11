using Testcontainers.Redis;

[assembly: AssemblyFixture(typeof(Hasana.Server.Apis.Tests.RedisContainer))]

namespace Hasana.Server.Apis.Tests;

/// <summary>One Redis container for the whole test run, for the tests of several web containers sharing live updates.</summary>
public sealed class RedisContainer : IAsyncLifetime
{
    private readonly Testcontainers.Redis.RedisContainer _container = new RedisBuilder("redis:7").Build();

    /// <summary>The address the web containers under test reach Redis at.</summary>
    public string Address => _container.GetConnectionString();

    public async ValueTask InitializeAsync() => await _container.StartAsync();

    public async ValueTask DisposeAsync() => await _container.DisposeAsync();
}
