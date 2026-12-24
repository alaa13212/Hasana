using Hasana.Domain.Localisation;
using Hasana.Server.Client.Browser;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IBrowserDocument" /> that lets the test hide the page and pick how wide the screen is.</summary>
internal sealed class StubBrowserDocument : IBrowserDocument
{
    private readonly List<Func<Task>> _watchers = new();
    private readonly List<Func<bool, Task>> _phoneWatchers = new();

    public int Watchers => _watchers.Count;

    /// <summary>Completes when the page can be listened to.</summary>
    public Task Ready { get; set; } = Task.CompletedTask;

    /// <summary>Whether the screen is narrower than where panes sit beside the page; wide unless the test says otherwise.</summary>
    public bool IsNarrow { get; set; }

    /// <summary>Whether the screen is as narrow as a phone's; wide unless the test says otherwise.</summary>
    public bool IsPhone { get; set; }

    public Task SetLanguageAsync(Language language) => Task.CompletedTask;

    public async Task<IAsyncDisposable> WatchHiddenAsync(Func<Task> hidden)
    {
        await Ready;
        _watchers.Add(hidden);
        return new StopWatching(() => _watchers.Remove(hidden));
    }

    public async Task<IAsyncDisposable> WatchPhoneAsync(Func<bool, Task> changed)
    {
        _phoneWatchers.Add(changed);
        await changed(IsPhone);
        return new StopWatching(() => _phoneWatchers.Remove(changed));
    }

    public Task<bool> IsNarrowAsync() => Task.FromResult(IsNarrow);

    /// <summary>Turns the screen into a phone's, or back into a wide one.</summary>
    public async Task ResizeAsync(bool isPhone)
    {
        IsPhone = isPhone;
        foreach (Func<bool, Task> watcher in _phoneWatchers.ToList())
            await watcher(isPhone);
    }

    /// <summary>Hides the page, as switching tabs or closing one would.</summary>
    public async Task HideAsync()
    {
        foreach (Func<Task> watcher in _watchers.ToList())
            await watcher();
    }
}
