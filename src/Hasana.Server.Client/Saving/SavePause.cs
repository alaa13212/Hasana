namespace Hasana.Server.Client.Saving;

/// <summary>Waits for a pause in typing before it runs <paramref name="save" />, for no more than ten seconds while the typing goes on.</summary>
/// <param name="idle">How long after the last change to save.</param>
public sealed class SavePause(TimeProvider clock, TimeSpan idle, Func<Task> save) : IDisposable
{
    /// <summary>How long after a save that got no answer the next one follows.</summary>
    public static readonly TimeSpan RETRY = TimeSpan.FromSeconds(5);

    private static readonly TimeSpan MAX_WAIT = TimeSpan.FromSeconds(10);

    private DateTimeOffset? _changedSince;
    private ITimer? _wait;
    private bool _isDisposed;

    /// <summary>Counts the waits, so that one dropped or replaced can be told from the one that waits now.</summary>
    private int _turn;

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
        _turn++;
        _wait?.Dispose();
        _wait = null;
    }

    /// <summary>Counts the longest wait from the next change on.</summary>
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

        SynchronizationContext? page = SynchronizationContext.Current;
        int turn = _turn;
        _wait = clock.CreateTimer(_ => RunOn(page, () => SaveUnlessDropped(turn)), null, wait, Timeout.InfiniteTimeSpan);
    }

    /// <summary>Runs <paramref name="work" /> on <paramref name="page" />, or right here when there is none.</summary>
    private static void RunOn(SynchronizationContext? page, Action work)
    {
        if (page is null)
            work();
        else
            page.Post(_ => work(), null);
    }

    /// <summary>Saves, unless the wait counted as <paramref name="turn" /> was dropped or replaced.</summary>
    private void SaveUnlessDropped(int turn)
    {
        if (turn == _turn)
            _ = save();
    }
}
