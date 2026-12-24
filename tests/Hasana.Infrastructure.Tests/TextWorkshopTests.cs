using Hasana.Infrastructure.Highlighting;
using Microsoft.Extensions.Logging.Abstractions;

namespace Hasana.Infrastructure.Tests;

public sealed class TextWorkshopTests : IDisposable
{
    private static readonly TimeSpan SHORT = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan LONG = TimeSpan.FromSeconds(30);

    private static readonly TextAsker FILE = new(TextPlace.File, null);
    private static readonly TextAsker MONA = new(TextPlace.File, 1);
    private static readonly TextAsker OMAR = new(TextPlace.File, 2);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly TextWorkshop _workshop = new(NullLogger<TextWorkshop>.Instance);
    private readonly ManualResetEventSlim _release = new();

    public void Dispose() => _release.Dispose();

    [Fact]
    public async Task Work_that_never_ends_is_given_up_and_holds_only_its_own_place()
    {
        TextWork<string> stuck = new(FILE, SHORT, _ =>
        {
            _release.Wait(CancellationToken.None);
            return "late";
        });

        Assert.Null(await _workshop.TryRunAsync(stuck, Ct));
        Assert.Equal("done", await _workshop.TryRunAsync(new TextWork<string>(FILE, LONG, _ => "done"), Ct));

        Assert.Null(await _workshop.TryRunAsync(stuck, Ct));
        Assert.Null(await _workshop.TryRunAsync(stuck, Ct));
        Assert.Null(await _workshop.TryRunAsync(new TextWork<string>(FILE, SHORT, _ => "no place"), Ct));
        Assert.Equal("done", await _workshop.TryRunAsync(new TextWork<string>(new TextAsker(TextPlace.RichText, null), LONG, _ => "done"), Ct));

        _release.Set();
        Assert.Equal("done", await _workshop.TryRunAsync(new TextWork<string>(FILE, LONG, _ => "done"), Ct));
    }

    [Fact]
    public async Task Work_that_fails_gives_nothing_and_its_place_is_free_again()
    {
        for (int i = 0; i < 5; i++)
            Assert.Null(await _workshop.TryRunAsync(new TextWork<string>(FILE, LONG, _ => throw new InvalidOperationException()), Ct));

        Assert.Equal("done", await _workshop.TryRunAsync(new TextWork<string>(FILE, LONG, _ => "done"), Ct));
    }

    [Fact]
    public async Task A_reader_who_leaves_ends_the_wait()
    {
        using CancellationTokenSource left = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        Task<string?> reading = _workshop.TryRunAsync(new TextWork<string>(FILE, LONG, stop =>
        {
            stop.WaitHandle.WaitOne();
            stop.ThrowIfCancellationRequested();
            return null;
        }), left.Token);

        await left.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reading);
    }

    [Fact]
    public async Task One_person_never_holds_every_place_of_a_kind()
    {
        Task<string?>[] mine = Enumerable.Range(0, 5).Select(_ => _workshop.TryRunAsync(Waiting(MONA), Ct)).ToArray();

        Assert.Equal("done", await _workshop.TryRunAsync(new TextWork<string>(OMAR, LONG, _ => "done"), Ct));
        Assert.Equal("done", await _workshop.TryRunAsync(new TextWork<string>(FILE, LONG, _ => "done"), Ct));
        Assert.Equal("done", await _workshop.TryRunAsync(new TextWork<string>(MONA with { Place = TextPlace.RichText }, LONG, _ => "done"), Ct));

        _release.Set();
        Assert.All(await Task.WhenAll(mine), answer => Assert.Equal("released", answer));
    }

    [Fact]
    public async Task A_person_with_too_much_work_waiting_is_turned_away_at_once_until_some_of_it_ends()
    {
        Task<string?>[] accepted = Enumerable.Range(0, 12).Select(_ => _workshop.TryRunAsync(Waiting(MONA), Ct)).ToArray();

        Task<string?> refused = _workshop.TryRunAsync(new TextWork<string>(MONA, LONG, _ => "done"), Ct);
        Assert.True(refused.IsCompleted);
        Assert.Null(await refused);

        _release.Set();
        Assert.All(await Task.WhenAll(accepted), answer => Assert.Equal("released", answer));
        Assert.Equal("done", await _workshop.TryRunAsync(new TextWork<string>(MONA, LONG, _ => "done"), Ct));
    }

    [Fact]
    public async Task Work_that_is_not_a_persons_is_never_turned_away()
    {
        Task<string?>[] jobs = Enumerable.Range(0, 30).Select(_ => _workshop.TryRunAsync(Waiting(FILE), Ct)).ToArray();

        _release.Set();
        Assert.All(await Task.WhenAll(jobs), answer => Assert.Equal("released", answer));
    }

    [Fact]
    public async Task Work_that_gives_up_waiting_leaves_its_persons_share_free()
    {
        for (int i = 0; i < 3; i++)
        {
            Task<string?>[] running = [_workshop.TryRunAsync(Waiting(MONA), Ct), _workshop.TryRunAsync(Waiting(MONA), Ct)];
            string?[] waiting = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => _workshop.TryRunAsync(new TextWork<string>(MONA, SHORT, _ => "done"), Ct)));
            Assert.All(waiting, Assert.Null);

            _release.Set();
            Assert.All(await Task.WhenAll(running), answer => Assert.Equal("released", answer));
            _release.Reset();
        }

        Task<string?>[] later = Enumerable.Range(0, 5).Select(_ => _workshop.TryRunAsync(Waiting(MONA), Ct)).ToArray();
        _release.Set();
        Assert.All(await Task.WhenAll(later), answer => Assert.Equal("released", answer));
    }

    [Fact]
    public async Task A_held_place_does_one_step_at_a_time_and_is_free_once_its_last_step_ends()
    {
        IHeldTextPlace[] held = [await TakeAsync(MONA), await TakeAsync(MONA), await TakeAsync(OMAR)];
        Assert.Null(await held[0].TryRunAsync(SHORT, _ => Release("late"), Ct));
        Assert.Null(await held[0].TryRunAsync(SHORT, _ => "beside", Ct));

        held[0].Dispose();
        Assert.Null(await _workshop.TryTakeAsync(OMAR, SHORT, Ct));

        _release.Set();
        using IHeldTextPlace freed = await TakeAsync(OMAR);
        Assert.Equal("done", await freed.TryRunAsync(LONG, _ => "done", Ct));
        held[1].Dispose();
        held[2].Dispose();
    }

    [Fact]
    public async Task A_place_disposed_twice_is_freed_once()
    {
        IHeldTextPlace freed = await TakeAsync(MONA);
        using IHeldTextPlace kept = await TakeAsync(MONA);
        freed.Dispose();
        freed.Dispose();

        using IHeldTextPlace again = await TakeAsync(MONA);
        Assert.Null(await _workshop.TryTakeAsync(MONA, SHORT, Ct));

        using IHeldTextPlace last = await TakeAsync(OMAR);
        Assert.Null(await _workshop.TryTakeAsync(FILE, SHORT, Ct));
    }

    private async Task<IHeldTextPlace> TakeAsync(TextAsker asker) => await _workshop.TryTakeAsync(asker, LONG, Ct) ?? throw new InvalidOperationException("No place is free.");

    private TextWork<string> Waiting(TextAsker asker) => new(asker, LONG, _ => Release("released"));

    /// <summary>Gives <paramref name="answer" /> once the test releases it.</summary>
    private string Release(string answer)
    {
        _release.Wait(CancellationToken.None);
        return answer;
    }
}
