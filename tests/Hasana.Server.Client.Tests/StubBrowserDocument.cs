using Hasana.Domain.Localisation;
using Hasana.Server.Client.Browser;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IBrowserDocument" /> that lets the test hide and show the page and pick how wide the screen is.</summary>
internal sealed class StubBrowserDocument : IBrowserDocument
{
    private readonly List<Func<Task>> _watchers = new();
    private readonly List<Func<Task>> _leftWatchers = new();
    private readonly List<Func<Task>> _shownWatchers = new();
    private readonly List<Action<string, string>> _pressedLinkWatchers = new();
    private readonly List<Action<string, bool>> _nearedWatchers = new();
    private readonly List<Func<bool, Task>> _phoneWatchers = new();

    public int Watchers => _watchers.Count + _leftWatchers.Count;

    /// <summary>Completes when the page can be listened to.</summary>
    public Task Ready { get; set; } = Task.CompletedTask;

    /// <summary>Completes when the browser has drawn the page.</summary>
    public Task Drawn { get; set; } = Task.CompletedTask;

    /// <summary>Whether the page is hidden as it opens; shown unless the test says otherwise.</summary>
    public bool IsHidden { get; set; }

    /// <summary>Whether the screen is narrower than where panes sit beside the page; wide unless the test says otherwise.</summary>
    public bool IsNarrow { get; set; }

    /// <summary>Whether the screen is as narrow as a phone's; wide unless the test says otherwise.</summary>
    public bool IsPhone { get; set; }

    /// <summary>Whether a page of Hasana was open before this one; none unless the test says otherwise.</summary>
    public bool HasPageBefore { get; set; }

    /// <summary>How many times the page was asked to go back.</summary>
    public int BackSteps { get; private set; }

    /// <summary>The paths the page was asked to go back to.</summary>
    public List<string> BackPaths { get; } = [];

    /// <summary>The places in the browser's history the page went to.</summary>
    public List<int> Places { get; } = [];

    /// <summary>Shows the page again as after it was hidden.</summary>
    public Task ShowAgainAsync() => Task.WhenAll(_shownWatchers.ToList().Select(shown => shown()));

    public Task SetLanguageAsync(Language language) => Task.CompletedTask;

    public Task<bool> IsHiddenAsync() => Task.FromResult(IsHidden);

    public async Task<IAsyncDisposable> WatchHiddenAsync(Func<Task> hidden)
    {
        await Ready;
        _watchers.Add(hidden);
        return new StopWatching(() => _watchers.Remove(hidden));
    }

    public async Task<IAsyncDisposable> WatchLeftAsync(Func<Task> left)
    {
        await Ready;
        _leftWatchers.Add(left);
        return new StopWatching(() => _leftWatchers.Remove(left));
    }

    public Task<IAsyncDisposable> WatchShownAsync(Func<Task> shown)
    {
        _shownWatchers.Add(shown);
        return Task.FromResult<IAsyncDisposable>(new StopWatching(() => _shownWatchers.Remove(shown)));
    }

    public async Task<IAsyncDisposable> WatchPhoneAsync(Func<bool, Task> changed)
    {
        _phoneWatchers.Add(changed);
        await changed(IsPhone);
        return new StopWatching(() => _phoneWatchers.Remove(changed));
    }

    public Task WhenDrawnAsync() => Drawn;

    public Task<IAsyncDisposable> WatchPressedLinksAsync(Action<string, string> pressed)
    {
        _pressedLinkWatchers.Add(pressed);
        return Task.FromResult<IAsyncDisposable>(new StopWatching(() => _pressedLinkWatchers.Remove(pressed)));
    }

    public Task<IAsyncDisposable> WatchNearedAsync(Action<string, bool> neared)
    {
        _nearedWatchers.Add(neared);
        return Task.FromResult<IAsyncDisposable>(new StopWatching(() => _nearedWatchers.Remove(neared)));
    }

    public Task<bool> IsNarrowAsync() => Task.FromResult(IsNarrow);

    public Task<bool> GoBackAsync()
    {
        BackSteps++;
        return Task.FromResult(HasPageBefore);
    }

    public Task<bool> GoBackToAsync(string path)
    {
        BackPaths.Add(path);
        return Task.FromResult(HasPageBefore);
    }

    public Task<bool> GoToPlaceAsync(int place)
    {
        Places.Add(place);
        return Task.FromResult(true);
    }

    /// <summary>Turns the screen into a phone's, or back into a wide one.</summary>
    public async Task ResizeAsync(bool isPhone)
    {
        IsPhone = isPhone;
        foreach (Func<bool, Task> watcher in _phoneWatchers.ToList())
            await watcher(isPhone);
    }

    /// <summary>Hides the page, as switching tabs or closing one would.</summary>
    public Task HideAsync() => TellAsync(_watchers);

    /// <summary>Leaves the page, as closing its tab would.</summary>
    public Task LeaveAsync() => TellAsync(_leftWatchers);

    /// <summary>Shows the page again, as coming back to its tab would.</summary>
    public Task ShowAsync() => TellAsync(_shownWatchers);

    private static async Task TellAsync(IEnumerable<Func<Task>> watchers)
    {
        foreach (Func<Task> watcher in watchers.ToList())
            await watcher();
    }
}
