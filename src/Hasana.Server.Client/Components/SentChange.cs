using System.Runtime.CompilerServices;

namespace Hasana.Server.Client.Components;

/// <summary>A change that was made on a screen and sent, as everything that shows it sees it: on its way, taken by the server, refused, or undone.</summary>
public sealed class SentChange
{
    private static readonly ConditionalWeakTable<Task, SentChange> KNOWN = new();
    private static readonly AsyncLocal<SentChange?> CURRENT = new();

    /// <summary>The change that the current method sends; null for none.</summary>
    public static SentChange? Current => CURRENT.Value;

    private readonly TaskCompletionSource _sending = new();
    private readonly List<Action> _followers = [];
    private Task? _undoing;

    /// <summary>Completes once the server took the change, and fails when it refused it.</summary>
    public Task Sending => _sending.Task;

    /// <summary>The undoing of the change, which fails when that is refused; null unless it was undone.</summary>
    public Task? Undoing => IsUndone ? _undoing : null;

    /// <summary>Whether the person is still offered to undo the change.</summary>
    public bool IsOffered { get; set; }

    /// <summary>Whether the person undid the change and the server did not refuse that.</summary>
    public bool IsUndone { get; private set; }

    /// <summary>Whether the change was refused or could not be sent.</summary>
    public bool HasFailed { get; private set; }

    /// <summary>The moment the server had accepted the change; the last there is until then.</summary>
    public long SentAt { get; private set; } = long.MaxValue;

    /// <summary>The moment the server had undone the change; the last there is until then.</summary>
    public long UndoneAt { get; private set; } = long.MaxValue;

    public SentChange() => KNOWN.Add(Sending, this);

    /// <summary>The change that <paramref name="sending" /> sends.</summary>
    public static SentChange Of(Task sending)
    {
        if (KNOWN.TryGetValue(sending, out SentChange? known))
            return known;

        SentChange change = new();
        if (!sending.IsCompleted)
            KNOWN.Add(sending, change);

        _ = change.SendAsync(() => sending);
        return change;
    }

    /// <summary>Runs <paramref name="follower" /> each time the change is refused, is undone or is no longer undone.</summary>
    public void Follow(Action follower) => _followers.Add(follower);

    /// <summary>Runs <paramref name="send" />, which sends the change.</summary>
    /// <returns><see cref="Sending" />.</returns>
    public Task SendAsync(Func<Task> send)
    {
        _ = RunAsync(send);
        return Sending;
    }

    /// <summary>Completes once the change, and an undoing of it, are on their way no more.</summary>
    public async Task WhenSettledAsync()
    {
        await Task.WhenAny(Sending);
        if (Undoing is { } undoing)
            await Task.WhenAny(undoing);
    }

    /// <summary>Has everything show the change as undone at once, runs <paramref name="undo" /> once the server took the change, and shows the change again when that fails.</summary>
    public Task UndoAsync(Func<Task> undo)
    {
        IsUndone = true;
        Task undoing = _undoing = RunUndoAsync(undo);
        Tell();
        return undoing;
    }

    private async Task RunAsync(Func<Task> send)
    {
        CURRENT.Value = this;
        try
        {
            await send();
        }
        catch (Exception failure)
        {
            HasFailed = true;
            Tell();
            _sending.SetException(failure);
            return;
        }

        SentAt = ShownMoment.Next();
        _sending.SetResult();
    }

    private async Task RunUndoAsync(Func<Task> undo)
    {
        await Task.WhenAny(Sending);
        if (HasFailed)
            return;

        try
        {
            await undo();
            UndoneAt = ShownMoment.Next();
        }
        catch
        {
            IsUndone = false;
            Tell();
            throw;
        }
    }

    private void Tell()
    {
        foreach (Action follower in _followers.ToList())
            follower();
    }
}
