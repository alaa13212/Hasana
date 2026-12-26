namespace Hasana.Server.Client.Components;

/// <summary>What a page shows: what it last read with the person's changes made to it at once, which are sent one after another in the order made.</summary>
/// <param name="onShown">Runs when something else than a read changes what to show.</param>
public sealed class ShownWithChanges<T>(Action onShown) where T : class
{
    private readonly List<Change> _unread = [];
    private Task _sending = Task.CompletedTask;
    private long _moment;
    private long _readAt;

    /// <summary>What was last read, without the changes made since; null until the first read.</summary>
    public T? Read { get; private set; }

    /// <summary>What to show; null until the first read.</summary>
    public T? Shown { get; private set; }

    /// <summary>Forgets what was read and every change made to it.</summary>
    public void Clear()
    {
        _unread.Clear();
        _readAt = ++_moment;
        Read = null;
        Shown = null;
    }

    /// <summary>Shows what <paramref name="read" /> gives with the changes made to it that it may not hold yet, unless a read that began later was shown before.</summary>
    public async Task ReadAsync(Func<Task<T>> read)
    {
        long began = ++_moment;
        T answer = await read();
        if (began < _readAt)
            return;

        _readAt = began;
        _unread.RemoveAll(change => change.SentAt < began);
        Read = answer;
        ShowAnew();
    }

    /// <summary>Shows <paramref name="make" /> at once, runs <paramref name="send" /> once the changes before it were sent, and takes the change back when that fails.</summary>
    public Task MakeAsync(Func<T, T> make, Func<Task> send)
    {
        Change change = new(make, send);
        _unread.Add(change);
        if (Shown is { } shown)
            Shown = make(shown);

        onShown();
        _sending = SendAfterAsync(_sending, change);
        return _sending;
    }

    private async Task SendAfterAsync(Task earlier, Change change)
    {
        await Task.WhenAny(earlier);
        try
        {
            await change.Send();
            change.SentAt = ++_moment;
        }
        catch
        {
            _unread.Remove(change);
            ShowAnew();
            onShown();
            throw;
        }
    }

    private void ShowAnew() => Shown = Read is null ? null : _unread.Aggregate(Read, (shown, change) => change.Make(shown));

    /// <summary>A change made to what is shown.</summary>
    private sealed class Change(Func<T, T> make, Func<Task> send)
    {
        public Func<T, T> Make { get; } = make;

        public Func<Task> Send { get; } = send;

        /// <summary>The moment the server had accepted the change; the last there is until then.</summary>
        public long SentAt { get; set; } = long.MaxValue;
    }
}
