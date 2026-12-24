using Hasana.Infrastructure.Highlighting;
using Microsoft.Extensions.Logging.Abstractions;

namespace Hasana.Infrastructure.Tests;

public sealed class TextWorkshopTests : IDisposable
{
    private static readonly TimeSpan SHORT = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan LONG = TimeSpan.FromSeconds(30);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly TextWorkshop _workshop = new(NullLogger<TextWorkshop>.Instance);
    private readonly ManualResetEventSlim _release = new();

    public void Dispose() => _release.Dispose();

    [Fact]
    public async Task Work_that_never_ends_is_given_up_and_holds_only_its_own_place()
    {
        TextWork<string> stuck = new(TextPlace.File, SHORT, _ =>
        {
            _release.Wait(CancellationToken.None);
            return "late";
        });

        Assert.Null(await _workshop.TryRunAsync(stuck, Ct));
        Assert.Equal("done", await _workshop.TryRunAsync(new TextWork<string>(TextPlace.File, LONG, _ => "done"), Ct));

        Assert.Null(await _workshop.TryRunAsync(stuck, Ct));
        Assert.Null(await _workshop.TryRunAsync(stuck, Ct));
        Assert.Null(await _workshop.TryRunAsync(new TextWork<string>(TextPlace.File, SHORT, _ => "no place"), Ct));
        Assert.Equal("done", await _workshop.TryRunAsync(new TextWork<string>(TextPlace.RichText, LONG, _ => "done"), Ct));

        _release.Set();
        Assert.Equal("done", await _workshop.TryRunAsync(new TextWork<string>(TextPlace.File, LONG, _ => "done"), Ct));
    }

    [Fact]
    public async Task Work_that_fails_gives_nothing_and_its_place_is_free_again()
    {
        for (int i = 0; i < 5; i++)
            Assert.Null(await _workshop.TryRunAsync(new TextWork<string>(TextPlace.File, LONG, _ => throw new InvalidOperationException()), Ct));

        Assert.Equal("done", await _workshop.TryRunAsync(new TextWork<string>(TextPlace.File, LONG, _ => "done"), Ct));
    }

    [Fact]
    public async Task A_reader_who_leaves_ends_the_wait()
    {
        using CancellationTokenSource left = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        Task<string?> reading = _workshop.TryRunAsync(new TextWork<string>(TextPlace.File, LONG, stop =>
        {
            stop.WaitHandle.WaitOne();
            stop.ThrowIfCancellationRequested();
            return null;
        }), left.Token);

        await left.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reading);
    }
}
