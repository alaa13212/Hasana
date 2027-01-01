using Hasana.Infrastructure.Highlighting;
using Microsoft.Extensions.Logging.Abstractions;

namespace Hasana.Infrastructure.Tests;

public sealed class TextWorkshopTests : IDisposable
{
    private static readonly TimeSpan LONG = TimeSpan.FromSeconds(30);

    private static readonly TextAsker FILE = new(TextPlace.File, null);
    private static readonly TextAsker MONA = new(TextPlace.File, 1);
    private static readonly TextAsker OMAR = new(TextPlace.File, 2);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly TextWorkshop _workshop = new(NullLogger<TextWorkshop>.Instance);
    private readonly ManualResetEventSlim _release = new();

    public void Dispose() => _release.Dispose();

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

    private TextWork<string> Waiting(TextAsker asker) => new(asker, LONG, _ => Release("released"));

    /// <summary>Gives <paramref name="answer" /> once the test releases it.</summary>
    private string Release(string answer)
    {
        _release.Wait(CancellationToken.None);
        return answer;
    }
}
