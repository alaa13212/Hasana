using Hasana.Domain.Localisation;
using Hasana.Server.Client.Browser;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IBrowserDocument" /> that lets the test hide the page.</summary>
internal sealed class StubBrowserDocument : IBrowserDocument
{
    private readonly List<Func<Task>> _watchers = new();

    public int Watchers => _watchers.Count;

    /// <summary>Completes when the page can be listened to.</summary>
    public Task Ready { get; set; } = Task.CompletedTask;

    public Task SetLanguageAsync(Language language) => Task.CompletedTask;

    public async Task<IAsyncDisposable> WatchHiddenAsync(Func<Task> hidden)
    {
        await Ready;
        _watchers.Add(hidden);
        return new Stop(() => _watchers.Remove(hidden));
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
