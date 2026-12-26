using Hasana.Server.Client.Offline;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IBrowserCopies" /> in memory.</summary>
internal sealed class StubBrowserCopies : IBrowserCopies
{
    private readonly List<string> _order = [];

    public Dictionary<string, string> Texts { get; } = new();

    /// <summary>The label of each copy, by its key.</summary>
    public Dictionary<string, string> Labels { get; } = new();

    /// <summary>What every call waits for before it does anything; a source that never completes is a database that never answers.</summary>
    public Task Answering { get; set; } = Task.CompletedTask;

    public async Task<string?> GetAsync(string key)
    {
        await Answering;
        return Texts.GetValueOrDefault(key);
    }

    public async Task<IReadOnlyList<string?>> GetLabelsAsync(IReadOnlyList<string> keys)
    {
        await Answering;
        return keys.Select(key => Labels.GetValueOrDefault(key)).ToList();
    }

    public async Task SetAsync(OwnedCopy copy)
    {
        await Answering;
        if (Texts.GetValueOrDefault(IBrowserCopies.OWNER) != copy.Owner)
            return;

        Texts[copy.Key] = copy.Text;
        Labels[copy.Key] = copy.Label;
        _order.Remove(copy.Key);
        _order.Insert(0, copy.Key);
    }

    public async Task MarkAsync(string key, string text)
    {
        await Answering;
        Texts[key] = text;
    }

    public async Task<IReadOnlyList<string>> ListAsync()
    {
        await Answering;
        return _order.ToList();
    }

    public async Task RemoveAsync(IReadOnlyList<string> keys)
    {
        await Answering;
        foreach (string key in keys)
        {
            Texts.Remove(key);
            Labels.Remove(key);
            _order.Remove(key);
        }
    }

    public async Task ClearAsync()
    {
        await Answering;
        Texts.Clear();
        Labels.Clear();
        _order.Clear();
    }
}
