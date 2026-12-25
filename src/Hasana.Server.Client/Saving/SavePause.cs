namespace Hasana.Server.Client.Saving;

/// <summary>Waits for a pause in typing before it runs <paramref name="save" />, for no more than ten seconds while the typing goes on.</summary>
/// <param name="idle">How long after the last change to save.</param>
public sealed class SavePause(TimeProvider clock, TimeSpan idle, Func<Task> save) : IDisposable
{
    /// <summary>How long after a save that got no answer the next one follows.</summary>
    public static readonly TimeSpan RETRY = TimeSpan.FromSeconds(5);

    private static readonly TimeSpan MAX_WAIT = TimeSpan.FromSeconds(10);

    private DateTimeOffset? _changedSince;
    private CancellationTokenSource? _wait;
    private bool _isDisposed;

    /// <summary>Saves once nothing more is typed for a while.</summary>
    public void Await()
    {
        DateTimeOffset now = clock.GetUtcNow();
        _changedSince ??= now;
        TimeSpan left = _changedSince.Value + MAX_WAIT - now;
        TimeSpan wait = left < idle ? left : idle;
        Schedule(wait > TimeSpan.Zero ? wait : TimeSpan.Zero);
    }

    /// <summary>Saves again after a save that got no answer.</summary>
    public void Retry() => Schedule(RETRY);

    /// <summary>Drops the save that waits.</summary>
    public void Cancel()
    {
        _wait?.Cancel();
        _wait?.Dispose();
        _wait = null;
    }

    /// <summary>Counts the longest wait from the next change on, as what was typed is on its way or needs no save.</summary>
    public void Reset() => _changedSince = null;

    /// <summary>Drops the save that waits and takes no other.</summary>
    public void Dispose()
    {
        _isDisposed = true;
        Cancel();
    }

    private void Schedule(TimeSpan wait)
    {
        Cancel();
        if (_isDisposed)
            return;

        _wait = new CancellationTokenSource();
        _ = SaveAfterAsync(wait, _wait.Token);
    }

    private async Task SaveAfterAsync(TimeSpan wait, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(wait, clock, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        await save();
    }
}
