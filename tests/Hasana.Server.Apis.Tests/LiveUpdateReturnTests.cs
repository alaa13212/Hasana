using Hasana.Application.LiveUpdates;

namespace Hasana.Server.Apis.Tests;

/// <summary>How soon a page's live updates return after they broke, once a call of the page is answered again.</summary>
public sealed class LiveUpdateReturnTests(PostgresContainer postgres) : IAsyncLifetime
{
    /// <summary>The longest wait after a call was answered.</summary>
    private static readonly TimeSpan SPREAD = TimeSpan.FromSeconds(2);

    /// <summary>How long after one wait was shortened another may be.</summary>
    private static readonly TimeSpan HURRY_EVERY = TimeSpan.FromSeconds(30);

    /// <summary>Well within the wait that several failures lead to.</summary>
    private static readonly TimeSpan WITHIN_BACK_OFF = TimeSpan.FromSeconds(10);

    private readonly BreakableNetwork _network = new();
    private readonly ChangeSignal _signal = new();
    private TestWorkspace _workspace = null!;
    private IAsyncDisposable _watch = null!;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres, HasanaServer.WebOnly);
        _watch = await _workspace.Server.ChangeFeedThrough(_workspace.Admin.Browser, _network).WatchAsync(LiveItem.ProjectList, _signal.SignalAsync);
        _network.IsBroken = true;
        _workspace.Server.Clock.Advance(TimeSpan.FromHours(1));
        for (int failure = 0; failure < 5; failure++)
        {
            await _network.WaitForFailureAsync();
            await _signal.AssertNoneAsync();
            if (failure < 4)
                _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _watch.DisposeAsync();
        await _workspace.DisposeAsync();
    }

    [Fact]
    public async Task They_return_within_two_seconds_of_an_answer_but_not_in_the_same_instant()
    {
        _network.IsBroken = false;
        _workspace.Server.Clock.Advance(WITHIN_BACK_OFF);
        await _signal.AssertNoneAsync();

        _network.Hasana.Answer();
        await _signal.AssertNoneAsync();
        _workspace.Server.Clock.Advance(SPREAD);

        await _signal.WaitAsync();
        await _signal.AssertNoneAsync();
    }

    [Fact]
    public async Task Answers_shorten_a_wait_once_in_half_a_minute_while_the_hub_still_cannot_be_reached()
    {
        _network.Hasana.Answer();
        await _network.AssertNoFailureAsync();
        _workspace.Server.Clock.Advance(SPREAD);
        await _network.WaitForFailureAsync();
        await _signal.AssertNoneAsync();

        _network.Hasana.Answer();
        await _signal.AssertNoneAsync();
        _workspace.Server.Clock.Advance(WITHIN_BACK_OFF);

        await _network.AssertNoFailureAsync();
        _workspace.Server.Clock.Advance(HURRY_EVERY - WITHIN_BACK_OFF);
        await _signal.AssertNoneAsync();
        _workspace.Server.Clock.Advance(SPREAD);
        await _network.WaitForFailureAsync();
    }
}
