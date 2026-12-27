using Hasana.Application.Tasks;

namespace Hasana.Server.Client.Components;

/// <summary>What was last read of something and the changes made to it since.</summary>
/// <param name="withRow">What a change of a task's row makes of it; null for something without such rows.</param>
public sealed class ShownState<T>(Func<T, RowChange, T>? withRow) : IRowsShown where T : class
{
    private readonly List<ShownChange<T>> _unread = [];
    private long _readAt;

    /// <summary>What was last read, without the changes made since; null until the first read.</summary>
    public T? Read { get; private set; }

    /// <summary>What to show; null until the first read.</summary>
    public T? Shown { get; private set; }

    /// <summary>Completes once the last change that was made was sent or taken back.</summary>
    public Task Sending { get; private set; } = Task.CompletedTask;

    /// <summary>Tells the screen that shows this of what something else than a read of its own changed.</summary>
    public Action? OnShown { get; set; }

    /// <summary>Another state with the same read and changes.</summary>
    public ShownState<T> Copy()
    {
        ShownState<T> copy = new(withRow) { _readAt = _readAt, Read = Read, Shown = Shown, Sending = Sending };
        copy._unread.AddRange(_unread);
        return copy;
    }

    /// <summary>Shows <paramref name="read" />, the read of which began at <paramref name="began" />, with the changes made to it that it may not hold yet, unless a read that began later was shown before; whether it does.</summary>
    public bool Take(T read, long began)
    {
        if (began < _readAt)
            return false;

        _readAt = began;
        _unread.RemoveAll(change => change.SentAt < began);
        Read = read;
        Refresh();
        return true;
    }

    /// <summary>Shows what was read with the changes that did not fail.</summary>
    public void Refresh()
    {
        _unread.RemoveAll(change => change.HasFailed);
        Shown = Read is null ? null : _unread.Aggregate(Read, (shown, change) => change.Make(shown));
    }

    /// <summary>Shows <paramref name="make" /> too, runs <paramref name="send" /> once the changes before it were sent, and takes the change back when that fails.</summary>
    public Task SendAsync(Func<T, T> make, Func<Task> send)
    {
        ShownChange<T> change = new(make);
        Add(change);
        OnShown?.Invoke();
        return Sending = SendAfterAsync(change, send);
    }

    public void Follow(SentRowChange change)
    {
        if (withRow is not null)
            Follow(shown => withRow(shown, change.Row), change.Sending);
    }

    public TaskRow? FindRow(long taskId)
    {
        if (withRow is null || Shown is not { } shown)
            return null;

        TaskRow? found = null;
        withRow(shown, new RowChange(taskId, row => found = row));
        return found;
    }

    /// <summary>Shows <paramref name="make" /> too, which something else sends as <paramref name="sending" />, until that fails.</summary>
    public void Follow(Func<T, T> make, Task sending)
    {
        ShownChange<T> made = new(make);
        Add(made);
        OnShown?.Invoke();
        _ = SettleAsync(made, sending);
    }

    private async Task SettleAsync(ShownChange<T> made, Task sending)
    {
        await Task.WhenAny(sending);
        if (sending.IsCompletedSuccessfully)
        {
            made.SentAt = ShownMoment.Next();
            return;
        }

        Fail(made);
    }

    private void Add(ShownChange<T> change)
    {
        _unread.Add(change);
        if (Shown is not null)
            Shown = change.Make(Shown);
    }

    private async Task SendAfterAsync(ShownChange<T> change, Func<Task> send)
    {
        await Task.WhenAny(Sending);
        try
        {
            await send();
            change.SentAt = ShownMoment.Next();
        }
        catch
        {
            Fail(change);
            throw;
        }
    }

    private void Fail(ShownChange<T> change)
    {
        change.HasFailed = true;
        Refresh();
        OnShown?.Invoke();
    }
}
