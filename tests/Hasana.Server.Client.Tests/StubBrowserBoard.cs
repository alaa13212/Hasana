using Hasana.Server.Client.Browser;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IBrowserBoard" /> that records when dragging is switched on and off and lets the test drop a card.</summary>
internal sealed class StubBrowserBoard : IBrowserBoard
{
    private Func<BoardDrop, Task>? _onDropped;

    /// <summary>How many times dragging was switched on.</summary>
    public int Enabled { get; private set; }

    /// <summary>Whether dragging is on now.</summary>
    public bool IsDragging => _onDropped is not null;

    public Task<IAsyncDisposable> EnableDraggingAsync(ElementReference board, Func<BoardDrop, Task> onDropped)
    {
        Enabled++;
        _onDropped = onDropped;
        return Task.FromResult<IAsyncDisposable>(new Stop(() => _onDropped = null));
    }

    /// <summary>Drops a card as the browser would.</summary>
    public Task DropAsync(BoardDrop drop) => _onDropped!(drop);

    private sealed class Stop(Action stop) : IAsyncDisposable
    {
        public ValueTask DisposeAsync()
        {
            stop();
            return ValueTask.CompletedTask;
        }
    }
}
