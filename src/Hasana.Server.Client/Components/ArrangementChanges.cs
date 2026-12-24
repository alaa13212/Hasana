using Hasana.Domain.HomePages;

namespace Hasana.Server.Client.Components;

/// <summary>The arrangement the Home page shows: the one last read with the person's changes made to it at once, which are sent one after another in the order made.</summary>
public sealed class ArrangementChanges
{
    private Task _sending = Task.CompletedTask;
    private int _madeCount;
    private int _unsentCount;

    /// <summary>The arrangement to show; null until it is first read.</summary>
    public WidgetArrangement? Shown { get; private set; }

    /// <summary>Whether every change was sent.</summary>
    public bool HasSentAll => _unsentCount == 0;

    /// <summary>Shows what <paramref name="read" /> gives, unless a change made meanwhile or still to be sent outdates it.</summary>
    public async Task ReadAsync(Func<Task<WidgetArrangement>> read)
    {
        int made = _madeCount;
        WidgetArrangement arrangement = await read();
        if (made == _madeCount && HasSentAll)
            Shown = arrangement;
    }

    /// <summary>Shows <paramref name="next" /> at once and runs <paramref name="send" /> once the changes before it were sent.</summary>
    public Task MakeAsync(WidgetArrangement next, Func<Task> send)
    {
        Shown = next;
        _madeCount++;
        _unsentCount++;
        _sending = SendAfterAsync(_sending, send);
        return _sending;
    }

    private async Task SendAfterAsync(Task earlier, Func<Task> send)
    {
        await Task.WhenAny(earlier);
        try
        {
            await send();
        }
        finally
        {
            _unsentCount--;
        }
    }
}
