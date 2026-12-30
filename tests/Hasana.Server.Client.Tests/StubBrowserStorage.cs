using Hasana.Server.Client.Browser;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IBrowserStorage" /> in memory.</summary>
internal sealed class StubBrowserStorage : IBrowserStorage
{
    public Dictionary<string, string> Values { get; } = new();

    /// <summary>The keys whose value is read only once its task completes, with that task's answer.</summary>
    public Dictionary<string, Task<string?>> Held { get; } = new();

    public Task<string?> GetAsync(string key) => Held.GetValueOrDefault(key) ?? Task.FromResult(Values.GetValueOrDefault(key));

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

    public Task<IReadOnlyDictionary<string, string>> ListAsync(string prefix) =>
        Task.FromResult<IReadOnlyDictionary<string, string>>(Values.Where(pair => pair.Key.StartsWith(prefix, StringComparison.Ordinal)).ToDictionary());

    public Task<bool> SwapAsync(StorageSwap swap)
    {
        if (Values.GetValueOrDefault(swap.Key) != swap.Expected)
            return Task.FromResult(false);

        if (swap.Next is { } next)
            Values[swap.Key] = next;
        else
            Values.Remove(swap.Key);

        return Task.FromResult(true);
    }
}
