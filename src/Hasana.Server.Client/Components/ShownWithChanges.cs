using Hasana.Application.Refusals;
using Hasana.Application.Tasks;

namespace Hasana.Server.Client.Components;

/// <summary>What a page shows: what it last read with the person's changes made to it at once, which are sent one after another in the order made.</summary>
/// <param name="onShown">Runs when something else than a read changes what to show.</param>
/// <param name="onMade">Runs with each change to something read, once it shows and is on its way; null for nothing.</param>
public sealed class ShownWithChanges<T>(Action onShown, Action<MadeChange<T>>? onMade = null) where T : class
{
    private readonly Func<T, RowChange, T>? _withRow;
    private ShownState<T>? _held;
    private IShownBefore? _before;
    private object? _key;

    /// <summary>What <see cref="Resume" /> was told of when what is shown was read or kept; null for none.</summary>
    private object? _shownKey;

    /// <summary>What <see cref="Resume" /> was told of when a read was last answered; null for none since something kept was shown.</summary>
    private object? _answeredKey;

    /// <summary>What a change of a task's row makes of what is shown; null for something without such rows.</summary>
    public Func<T, RowChange, T>? WithRow
    {
        init => _withRow = value;
    }

    /// <summary>What was last read, without the changes made since; null until the first read.</summary>
    public T? Read => State.Read;

    /// <summary>What to show; null until the first read.</summary>
    public T? Shown => State.Shown;

    private ShownState<T> State => _held ??= new ShownState<T>(_withRow) { OnShown = onShown };

    /// <summary>Forgets what was read and every change made to it, and keeps no more of it.</summary>
    public void Clear()
    {
        LetGo();
        _held = null;
        _before = null;
        _key = null;
        _shownKey = null;
        _answeredKey = null;
    }

    /// <summary>Whether what is shown was read for <paramref name="key" />, and is not left from another until that read is answered.</summary>
    public bool IsReadFor(object key) => Shown is not null && key.Equals(_shownKey);

    /// <summary>Whether a read for <paramref name="key" /> was answered, rather than only something kept from before being shown.</summary>
    public bool IsAnsweredFor(object key) => IsReadFor(key) && key.Equals(_answeredKey);

    /// <summary>
    ///     Shows what <paramref name="before" /> kept under <paramref name="key" />, changes on their way included, and keeps there what is read from here on.
    ///     What is shown stays when nothing was kept.
    /// </summary>
    /// <returns>Whether something was kept that shows now.</returns>
    public bool Resume(IShownBefore before, object key)
    {
        if (key.Equals(_key))
            return false;

        _before = before;
        _key = key;
        if (before.Find<T>(key) is { } kept)
        {
            LetGo();
            _held = kept;
            _shownKey = key;
            _answeredKey = null;
            kept.OnShown = onShown;
            onShown();
            return true;
        }

        if (Read is not null)
        {
            ShownState<T> copy = State.Copy();
            LetGo();
            _held = copy;
            copy.OnShown = onShown;
        }

        return false;
    }

    /// <summary>Shows <paramref name="read" />, which something else read, with the changes made to it that it may not hold yet; nothing new when it is what was taken last.</summary>
    public void Take(T read)
    {
        if (!ReferenceEquals(read, Read))
            Show(read, ShownMoment.Next());
    }

    /// <summary>Shows what <paramref name="read" /> gives with the changes made to it that it may not hold yet, unless a read that began later was shown before.</summary>
    public async Task ReadAsync(Func<Task<T>> read)
    {
        long began = ShownMoment.Next();
        try
        {
            Show(await read(), began);
        }
        catch (RefusedException refused) when (refused.Reason != Refusal.NoConnection)
        {
            if (_key is { } key)
                _before?.Forget<T>(key);

            throw;
        }
    }

    /// <summary>Shows <paramref name="make" /> at once, runs <paramref name="send" /> once the changes before it were sent, and takes the change back when that fails.</summary>
    public Task MakeAsync(Func<T, T> make, Func<Task> send)
    {
        if (onMade is null)
            _before?.ForgetLike<T>(State);

        return SendAsync(new ShownChange<T>(make, new SentChange()), send);
    }

    /// <summary>Does what <see cref="MakeAsync" /> does with <paramref name="change" /> of a task's row, which everything kept that shows the task then shows too.</summary>
    public Task MakeRowAsync(RowChange change, Func<Task> send)
    {
        TaskRow? before = State.FindRow(change.TaskId);
        Task sending = SendAsync(new ShownChange<T>(shown => _withRow!(shown, change), new SentChange()) { TaskId = change.IsAlone ? change.TaskId : null }, send);
        _before?.Follow(new SentRowChange(change, sending) { Before = before }, State);
        return sending;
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

    /// <summary>Does what <see cref="MakeAsync" /> does with a change that <paramref name="send" /> answers with what to show from then on.</summary>
    public async Task ExchangeAsync(Func<T, T> make, Func<Task<T>> send)
    {
        T? answer = null;
        await MakeAsync(make, async () => answer = await send());
        Take(answer!);
    }

    /// <summary>Shows <paramref name="make" /> at once for a change that something else sends as <paramref name="sending" /> and tells the refusal of, and takes it back when that fails.</summary>
    public Task FollowAsync(Func<T, T> make, Task sending)
    {
        if (onMade is null)
            _before?.ForgetLike<T>(State);

        return FollowSendingAsync(make, sending);
    }

    /// <summary>Does what <see cref="FollowAsync" /> does with <paramref name="change" /> of a task's row, which everything kept that shows the task then shows too.</summary>
    public Task FollowRowAsync(RowChange change, Task sending)
    {
        TaskRow? before = State.FindRow(change.TaskId);
        Task following = FollowSendingAsync(shown => _withRow!(shown, change), sending);
        _before?.Follow(new SentRowChange(change, sending) { Before = before }, State);
        return following;
    }

    private Task FollowSendingAsync(Func<T, T> make, Task sending)
    {
        T? before = Shown;
        State.Follow(make, sending);
        TellMade(before, sending);
        return Task.WhenAny(sending);
    }

    private Task SendAsync(ShownChange<T> change, Func<Task> send)
    {
        T? before = Shown;
        Task sending = State.SendAsync(change, send);
        TellMade(before, sending);
        return sending;
    }

    /// <summary>Tells of a change made to what showed as <paramref name="before" />, unless nothing did.</summary>
    private void TellMade(T? before, Task sending)
    {
        if (before is not null)
            onMade?.Invoke(new MadeChange<T>(before, Shown!, sending));
    }

    /// <summary>Shows <paramref name="read" />, the read of which began at <paramref name="began" />, and keeps it.</summary>
    private void Show(T read, long began)
    {
        if (!State.Take(read, began))
            return;

        _shownKey = _key;
        _answeredKey = _key;
        if (_key is { } key)
            _before?.Keep(key, State);
    }

    /// <summary>Stops being told of what changes what was shown.</summary>
    private void LetGo()
    {
        if (_held?.OnShown == onShown)
            _held.OnShown = null;
    }
}
