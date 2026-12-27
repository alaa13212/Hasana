namespace Hasana.Server.Client.Components;

/// <summary>What a page shows: what it last read with the person's changes made to it at once, which are sent one after another in the order made.</summary>
/// <param name="onShown">Runs when something else than a read changes what to show.</param>
/// <param name="onMade">Runs with each change to something read, once it shows and is on its way; null for nothing.</param>
public sealed class ShownWithChanges<T>(Action onShown, Action<MadeChange<T>>? onMade = null) where T : class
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

    /// <summary>Shows <paramref name="read" />, which something else read, with the changes made to it that it may not hold yet; nothing new when it is what was taken last.</summary>
    public void Take(T read)
    {
        if (!ReferenceEquals(read, Read))
            Show(read, ++_moment);
    }

    /// <summary>Shows what <paramref name="read" /> gives with the changes made to it that it may not hold yet, unless a read that began later was shown before.</summary>
    public async Task ReadAsync(Func<Task<T>> read)
    {
        long began = ++_moment;
        T answer = await read();
        if (began >= _readAt)
            Show(answer, began);
    }

    /// <summary>Shows <paramref name="make" /> at once, runs <paramref name="send" /> once the changes before it were sent, and takes the change back when that fails.</summary>
    public Task MakeAsync(Func<T, T> make, Func<Task> send)
    {
        Change change = new(make, send);
        _unread.Add(change);
        T? before = Shown;
        if (before is not null)
            Shown = make(before);

        onShown();
        _sending = SendAfterAsync(_sending, change);
        if (before is not null)
            onMade?.Invoke(new MadeChange<T>(before, Shown!, _sending));

        return _sending;
    }

    /// <summary>Shows <paramref name="make" /> at once, runs <paramref name="trySend" /> once the changes before it were sent, and takes the change back when that fails or answers that it sent nothing.</summary>
    public async Task TryMakeAsync(Func<T, T> make, Func<Task<bool>> trySend)
    {
        bool isUnsent = false;
        try
        {
            await MakeAsync(make, async () =>
            {
                isUnsent = !await trySend();
                if (isUnsent)
                    throw new OperationCanceledException();
            });
        }
        catch (OperationCanceledException) when (isUnsent)
        {
        }
    }

    /// <summary>Shows <paramref name="make" /> at once for a change that something else sends as <paramref name="sending" /> and tells the refusal of, and takes it back when that fails.</summary>
    public Task FollowAsync(Func<T, T> make, Task sending) => Task.WhenAny(MakeAsync(make, () => sending));

    /// <summary>Shows <paramref name="read" />, the read of which began at <paramref name="began" />, with the changes made to it that it may not hold yet.</summary>
    private void Show(T read, long began)
    {
        _readAt = began;
        _unread.RemoveAll(change => change.SentAt < began);
        Read = read;
        ShowAnew();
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
