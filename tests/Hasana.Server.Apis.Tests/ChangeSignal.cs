namespace Hasana.Server.Apis.Tests;

/// <summary>Counts the live updates a test's watcher received and lets the test wait for the next one.</summary>
internal sealed class ChangeSignal
{
    private static readonly TimeSpan TIMEOUT = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan QUIET = TimeSpan.FromMilliseconds(200);

    private readonly SemaphoreSlim _received = new(0);

    /// <summary>The watcher's callback: counts one live update.</summary>
    public Task SignalAsync()
    {
        _received.Release();
        return Task.CompletedTask;
    }

    /// <summary>Waits for one live update to arrive.</summary>
    public async Task WaitAsync() => Assert.True(await _received.WaitAsync(TIMEOUT, TestContext.Current.CancellationToken), "No live update arrived.");

    /// <summary>Forgets every live update until none arrives within a short quiet time.</summary>
    public async Task DrainAsync()
    {
        while (await _received.WaitAsync(QUIET, TestContext.Current.CancellationToken))
        {
        }
    }

    /// <summary>Makes <paramref name="change" /> and waits for a live update that comes after it began.</summary>
    public async Task HearAsync(Func<Task> change)
    {
        await DrainAsync();
        await change();
        await WaitAsync();
    }

    /// <summary>Fails when a live update arrives within a short quiet time.</summary>
    public async Task AssertNoneAsync() => Assert.False(await _received.WaitAsync(QUIET, TestContext.Current.CancellationToken), "A live update arrived.");
}
