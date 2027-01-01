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
    public async Task Nothing_runs_once_it_is_stopped()
    {
        Task first = _refresh.AskAsync();
        Task second = _refresh.AskAsync();
        _refresh.Stop();

        _runs[0].SetResult();
        await Task.WhenAll(first, second, _refresh.AskAsync(), _refresh.HearAsync());

        Assert.Single(_runs);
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
