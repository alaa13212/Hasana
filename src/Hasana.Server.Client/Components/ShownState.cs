using Hasana.Application.Tasks;

namespace Hasana.Server.Client.Components;

/// <summary>What was last read of something and the changes made to it since, and those before that the person may still undo.</summary>
/// <param name="withRow">What a change of a task's row makes of it; null for something without such rows.</param>
public sealed class ShownState<T>(Func<T, RowChange, T>? withRow) : IRowsShown where T : class
{
    private readonly List<ShownChange<T>> _made = [];
    private long _readAt;

    /// <summary>What was last read, without the changes made since; null until the first read.</summary>
    public T? Read { get; private set; }

    /// <summary>What to show; null until the first read.</summary>
    public T? Shown { get; private set; }

    /// <summary>Tells the screen that shows this of what something else than a read of its own changed.</summary>
    public Action? OnShown { get; set; }

    /// <summary>Another state with the same read and changes.</summary>
    public ShownState<T> Copy()
    {
        ShownState<T> copy = new(withRow) { _readAt = _readAt, Read = Read, Shown = Shown };
        foreach (ShownChange<T> change in _made)
            copy.Hold(change.With(change.Before, change.Earlier));

        return copy;
    }

    /// <summary>Shows <paramref name="read" />, the read of which began at <paramref name="began" />, with the changes made to it that it may not hold yet, unless a read that began later was shown before; whether it does.</summary>
    public bool Take(T read, long began)
    {
        if (began < _readAt)
            return false;

        _readAt = began;
        foreach (ShownChange<T> change in _made.Where(change => change.Sent.SentAt < began))
            change.IsRead = true;

        Read = read;
        ForgetUndone(began);
        Refresh();
        return true;
    }

    /// <summary>Shows <paramref name="change" /> too, runs <paramref name="send" /> once the changes before it were sent, and takes the change back when that fails.</summary>
    public Task SendAsync(ShownChange<T> change, Func<Task> send)
    {
        List<SentChange> before = _made.Where(made => made.IsBefore(change)).Select(made => made.Sent).ToList();
        Add(change);
        return change.Sent.SendAsync(SendAfterAsync);

        async Task SendAfterAsync()
        {
            foreach (SentChange earlier in before)
                await earlier.WhenSettledAsync();

            await send();
        }
    }

    public void Follow(SentRowChange change)
    {
        if (withRow is not null)
            Follow(shown => withRow(shown, change.Row), change.Sending);
    }

    public bool Holds(SentChange change) => _made.Any(made => made.Sent == change);

    public TaskRow? FindRow(long taskId)
    {
        if (withRow is null || Shown is not { } shown)
            return null;

        TaskRow? found = null;
        withRow(shown, new RowChange(taskId, row => found = row));
        return found;
    }

    /// <summary>Shows <paramref name="make" /> too, which something else sends as <paramref name="sending" />, until that fails.</summary>
    public void Follow(Func<T, T> make, Task sending) => Add(new ShownChange<T>(make, SentChange.Of(sending)));

    private void Add(ShownChange<T> change)
    {
        Forget();
        Hold(change.With(Read, _made.Where(made => !made.IsRead).ToList()));
        Refresh();
        OnShown?.Invoke();
    }

    private void Hold(ShownChange<T> change)
    {
        _made.Add(change);
        change.Sent.Follow(() => Turn(change.Sent));
    }

    /// <summary>Shows <paramref name="sent" /> no more, or again, as it was refused or undone or not undone after all.</summary>
    private void Turn(SentChange sent)
    {
        if (!Holds(sent))
            return;

        Refresh();
        OnShown?.Invoke();
    }

    /// <summary>Shows what was read with the changes to show that it does not hold; while it may hold an undone one, what was read before that one with every later change.</summary>
    private void Refresh()
    {
        Forget();
        int undone = _made.FindIndex(change => change.Sent.IsUndone && change.Before is not null);
        Shown = undone < 0 ? Making(Read, _made.Where(change => !change.IsRead)) : ShownAfter(undone, _made.Count);
    }

    /// <summary>What was read before the change at <paramref name="undone" /> with the changes to show that were made since, but those from <paramref name="end" /> on.</summary>
    private T? ShownAfter(int undone, int end) => Making(_made[undone].Before, [.. _made[undone].Earlier, .. _made[undone..end]]);

    private static T? Making(T? read, IEnumerable<ShownChange<T>> changes) =>
        read is null ? null : changes.Where(change => change.IsHeld).Aggregate(read, (shown, change) => change.Make(shown));

    /// <summary>Forgets the undone changes that the read which began at <paramref name="began" /> holds no more, and what later changes knew of them.</summary>
    private void ForgetUndone(long began)
    {
        int first = _made.FindIndex(IsOver);
        if (first < 0)
            return;

        for (int index = _made.Count - 1; index > first; index--)
            _made[index] = _made[index].With(ShownAfter(first, index) ?? _made[index].Before, []);

        _made.RemoveAll(IsOver);

        bool IsOver(ShownChange<T> change) => change.Sent.IsUndone && change.Sent.UndoneAt < began;
    }

    /// <summary>Forgets the changes that failed, and those at the start that were read and are not offered to be undone.</summary>
    private void Forget()
    {
        _made.RemoveAll(change => change.Sent.HasFailed);
        _made.RemoveRange(0, _made.TakeWhile(change => change is { IsRead: true, Sent: { IsOffered: false, IsUndone: false } }).Count());
    }
}
