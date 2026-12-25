using Hasana.Server.Client.Offline;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IBrowserCopies" /> in memory.</summary>
internal sealed class StubBrowserCopies : IBrowserCopies
{
    private readonly List<string> _order = [];

    public Dictionary<string, string> Texts { get; } = new();

    public Task<string?> GetAsync(string key) => Task.FromResult(Texts.GetValueOrDefault(key));

    public Task SetAsync(string key, string text)
    {
        Texts[key] = text;
        _order.Remove(key);
        _order.Insert(0, key);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<string>> ListAsync() => Task.FromResult<IReadOnlyList<string>>(_order.ToList());

    public Task RemoveAsync(IReadOnlyList<string> keys)
    {
        foreach (string key in keys)
        {
            Texts.Remove(key);
            _order.Remove(key);
        }

        return Task.CompletedTask;
    }

    public Task ClearAsync()
    {
        Texts.Clear();
        _order.Clear();
        return Task.CompletedTask;
    }
}
