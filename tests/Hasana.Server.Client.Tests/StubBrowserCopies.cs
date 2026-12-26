using Hasana.Server.Client.Offline;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IBrowserCopies" /> in memory.</summary>
internal sealed class StubBrowserCopies : IBrowserCopies
{
    private readonly List<string> _order = [];
    private readonly Lock _transaction = new();

    public Dictionary<string, string> Texts { get; } = new();

    /// <summary>What every call waits for before it does anything; a source that never completes is a database that never answers.</summary>
    public Task Answering { get; set; } = Task.CompletedTask;

    public async Task<string?> GetAsync(string key)
    {
        await Answering;
        lock (_transaction)
            return Texts.GetValueOrDefault(key);
    }

    public async Task SetAsync(OwnedCopy copy)
    {
        await Answering;
        lock (_transaction)
        {
            if (Texts.GetValueOrDefault(IBrowserCopies.OWNER) != copy.Owner)
                return;

            Texts[copy.Key] = copy.Text;
            _order.Remove(copy.Key);
            _order.Insert(0, copy.Key);
        }
    }

    public async Task MarkAsync(string key, string text)
    {
        await Answering;
        lock (_transaction)
            Texts[key] = text;
    }

    public async Task<IReadOnlyList<string>> ListAsync()
    {
        await Answering;
        lock (_transaction)
            return _order.ToList();
    }

    public async Task RemoveAsync(IReadOnlyList<string> keys)
    {
        await Answering;
        lock (_transaction)
        {
            foreach (string key in keys)
            {
                Texts.Remove(key);
                _order.Remove(key);
            }
        }
    }

    public async Task ClearAsync()
    {
        await Answering;
        lock (_transaction)
        {
            Texts.Clear();
            _order.Clear();
        }
    }
}
