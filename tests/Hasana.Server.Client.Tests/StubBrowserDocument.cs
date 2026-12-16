using Hasana.Domain.Localisation;
using Hasana.Server.Client.Browser;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IBrowserDocument" /> that lets the test hide the page.</summary>
internal sealed class StubBrowserDocument : IBrowserDocument
{
    private readonly List<Func<Task>> _watchers = new();

    public int Watchers => _watchers.Count;

    public Task SetLanguageAsync(Language language) => Task.CompletedTask;

    public Task<IAsyncDisposable> WatchHiddenAsync(Func<Task> hidden)
    {
        _watchers.Add(hidden);
        return Task.FromResult<IAsyncDisposable>(new Stop(() => _watchers.Remove(hidden)));
    }

    /// <summary>Hides the page, as switching tabs or closing one would.</summary>
    public async Task HideAsync()
    {
        foreach (Func<Task> watcher in _watchers.ToList())
            await watcher();
    }

    private sealed class Stop(Action stop) : IAsyncDisposable
    {
        public ValueTask DisposeAsync()
        {
            stop();
            return ValueTask.CompletedTask;
        }
    }
}
