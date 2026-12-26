using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Primitives;

namespace Hasana.Server.Apis.Tests;

/// <summary>The server's configuration, with the settings that the calling test gave other values.</summary>
internal sealed class CallingTestConfiguration(IConfiguration server) : IConfiguration
{
    public string? this[string key]
    {
        get => CallingTest.Current?.Settings.TryGetValue(key, out string? value) == true ? value : server[key];
        set => server[key] = value;
    }

    public IConfigurationSection GetSection(string key) => server.GetSection(key);

    public IEnumerable<IConfigurationSection> GetChildren() => server.GetChildren();

    public IChangeToken GetReloadToken() => server.GetReloadToken();
}
