using Hasana.Server.Client.Offline;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IBrowserCopies" /> in memory.</summary>
internal sealed class StubBrowserCopies : IBrowserCopies
{
    private readonly List<string> _order = [];
    private readonly Lock _transaction = new();

    /// <summary>The marked texts, by their key.</summary>
    public Dictionary<string, string> Texts { get; } = new();

    /// <summary>The answer of each copy, by its key.</summary>
    public Dictionary<string, byte[]> Answers { get; } = new();

    /// <summary>The label of each copy, by its key.</summary>
    public Dictionary<string, string> Labels { get; } = new();

    /// <summary>What every call waits for before it does anything; a source that never completes is a database that never answers.</summary>
    public Task Answering { get; set; } = Task.CompletedTask;

    public async Task<string?> GetAsync(string key)
    {
        await Answering;
        lock (_transaction)
            return Texts.GetValueOrDefault(key);
    }

    public async Task<KeptCopy?> GetCopyAsync(string key)
    {
        await Answering;
        lock (_transaction)
            return Answers.TryGetValue(key, out byte[]? answer) ? new KeptCopy(Labels.GetValueOrDefault(key), answer) : null;
    }

    public async Task<IReadOnlyList<string?>> GetLabelsAsync(IReadOnlyList<string> keys)
    {
        await Answering;
        lock (_transaction)
            return keys.Select(key => Labels.GetValueOrDefault(key)).ToList();
    }

    public async Task SetAsync(OwnedCopy copy)
    {
        await Answering;
        lock (_transaction)
        {
            if (Texts.GetValueOrDefault(IBrowserCopies.OWNER) != copy.Owner)
                return;

            Answers[copy.Key] = copy.Answer;
            Labels[copy.Key] = copy.Label;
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
                Answers.Remove(key);
                Labels.Remove(key);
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
            Answers.Clear();
            Labels.Clear();
            _order.Clear();
        }
    }
}
