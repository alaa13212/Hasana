using Hasana.Server.Client.Browser;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IBrowserStorage" /> in memory.</summary>
internal sealed class StubBrowserStorage : IBrowserStorage
{
    public Dictionary<string, string> Values { get; } = new();

    public Task<string?> GetAsync(string key) => Task.FromResult(Values.GetValueOrDefault(key));

    public Task<bool> SetAsync(string key, string value)
    {
        Values[key] = value;
        return Task.FromResult(true);
    }

    public Task RemoveAsync(string key)
    {
        Values.Remove(key);
        return Task.CompletedTask;
    }
}
