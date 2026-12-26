using Hasana.Server.Client.Reading;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>Those who ask for a refresh at about the same time share one that begins after they asked.</summary>
public sealed class SharedRefreshTests
{
    private readonly FakeTimeProvider _clock = new();
    private readonly List<TaskCompletionSource> _runs = [];
    private readonly StubChanges _changes = new();
    private readonly SharedRefresh _refresh;

    public SharedRefreshTests() =>
        _refresh = new SharedRefresh(() =>
        {
            _runs.Add(new TaskCompletionSource());
            return _runs[^1].Task;
        }, _changes, _clock);

    [Fact]
    public async Task Those_who_ask_during_a_run_share_the_one_after_it()
    {
        Task first = _refresh.AskAsync();
        Task second = _refresh.AskAsync();
        Task third = _refresh.HearAsync();
        Assert.Single(_runs);

        _runs[0].SetResult();
        await first;
        Assert.False(second.IsCompleted);
        await AdvanceUntilRunAsync(2);
        _runs[1].SetResult();
        await Task.WhenAll(second, third);

        Assert.Equal(2, _runs.Count);
    }

    [Fact]
    public async Task A_run_that_failed_does_not_stop_the_next()
    {
        Task first = _refresh.AskAsync();
        Task second = _refresh.AskAsync();

        _runs[0].SetException(new InvalidOperationException("The server failed."));
        await Assert.ThrowsAsync<InvalidOperationException>(() => first);
        await AdvanceUntilRunAsync(2);
        _runs[1].SetResult();

        await second;
    }

    [Fact]
    public async Task A_live_update_during_a_change_that_nobody_refreshes_after_refreshes_itself()
    {
        TaskCompletionSource changing = new();
        _changes.UnderWay = changing.Task;
        Task heard = _refresh.HearAsync();
        Assert.Empty(_runs);

        changing.SetResult();
        await AdvanceUntilRunAsync();
        _runs[0].SetResult();

        await heard;
    }

    [Fact]
    public async Task A_live_update_does_not_wait_longer_than_its_patience_for_a_change()
    {
        _changes.UnderWay = new TaskCompletionSource().Task;
        Task heard = _refresh.HearAsync();

        _clock.Advance(SharedRefresh.PATIENCE);
        await AdvanceUntilRunAsync();
        _runs[0].SetResult();

        await heard;
    }

    [Fact]
    public async Task Nothing_runs_once_it_is_stopped()
    {
        Task first = _refresh.AskAsync();
        Task second = _refresh.AskAsync();
        _refresh.Stop();

        _runs[0].SetResult();
        await Task.WhenAll(first, second, _refresh.AskAsync(), _refresh.HearAsync());

        Assert.Single(_runs);
    }

    /// <summary>Moves the clock past the settling after a change until <paramref name="count" /> runs have begun.</summary>
    private async Task AdvanceUntilRunAsync(int count = 1)
    {
        while (_runs.Count < count)
        {
            _clock.Advance(SharedRefresh.SETTLING);
            await Task.Delay(TimeSpan.FromMilliseconds(5), TimeProvider.System, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>Early answers with a change under way for as long as the test says.</summary>
    private sealed class StubChanges : IEarlyAnswers
    {
        public Task UnderWay { get; set; } = Task.CompletedTask;

        public AskedRead Ask<TResult>(EarlyRead read) => throw new NotSupportedException();

        public void Offer(AskedRead asked) => throw new NotSupportedException();

        public EarlyBatch Start() => throw new NotSupportedException();

        public void Forget() => throw new NotSupportedException();

        public Task WhenChangedAsync() => UnderWay;
    }
}
